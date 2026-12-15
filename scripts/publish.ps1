#Requires -Version 5.1
<#
.SYNOPSIS
  Publishes the MCPFM MCP server and API as self-contained win-x64 executables, and optionally registers the
  MCP server with Claude Code and Claude Desktop.

.DESCRIPTION
  Uses the same publish flags as the CI release (.github/workflows/ci.yml), so the output matches the release zips:
    <Destination>\McpServer\McpServer.exe    single file; the MCP client starts it (stdio).
    <Destination>\Api\FootballManager.Api.exe + Iniciar-API.cmd    start the API with Iniciar-API.cmd (port 5120), or let the MCP server start it (MCPFM_API_AUTOSTART=true).
  No .NET runtime is needed to RUN the result; the .NET SDK is needed to publish.

  Each folder is replaced on every run (published to a staging folder first, then swapped by rename, so a failed or
  locked publish keeps the old install). Put local API settings in environment variables, not in the published appsettings.json.
  The plugin is NOT built here (it needs the game's BepInEx interop assemblies); see the README.

  Safe to call from another script (e.g. a future install.ps1): it writes nothing outside -Destination except
  with -Register, supports -WhatIf, and returns an object with the published paths.

.PARAMETER Destination
  Install folder. Default: %LOCALAPPDATA%\MCPFM.

.PARAMETER Register
  Also registers McpServer.exe as the 'football-manager' server in Claude Code (user scope, via the claude CLI)
  and merges it into Claude Desktop's claude_desktop_config.json (backup first, other keys kept; the MSIX copy is
  updated too when it exists). Re-running replaces the existing entry.

.PARAMETER ApiUrl
  Value for MCPFM_API_URL, only needed when the API is not on http://localhost:5120. Used with -Register.

.PARAMETER NoApiAutostart
  With -Register, do not set MCPFM_API_AUTOSTART=true on the registered entry. By default it is set, so the MCP server
  starts the API (Api\FootballManager.Api.exe next to its own folder, on the port of MCPFM_API_URL) when it isn't
  answering, instead of the user running Iniciar-API.cmd. The MCP server's own default is off.

.PARAMETER NotesPath
  Value for MCPFM_NOTES_PATH: the folder of the career notes (list_career_notes, read_career_notes, write_career_note),
  e.g. the Save folder inside the Football Manager 27 folder. Used with -Register (the MCP server passes it on to the
  API it starts). Without it the notes tools answer that they are not configured. Add MCPFM_NOTES_GIT=true (commit
  each write) and MCPFM_NOTES_GIT_PUSH=true (push) to the registered entry's env by hand if wanted.

.EXAMPLE
  .\scripts\publish.ps1 -WhatIf

.EXAMPLE
  .\scripts\publish.ps1 -Register -ApiUrl http://localhost:5200
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'MCPFM'),
    [switch]$Register,
    [string]$ApiUrl,
    [switch]$NoApiAutostart,
    [string]$NotesPath
)

$ErrorActionPreference = 'Stop'

function Get-RepoRoot { Split-Path -Parent $PSScriptRoot }

function Invoke-DotnetPublish {
    param([string]$Project, [string[]]$ExtraArgs, [string]$Output)
    $dotnetArgs = @('publish', $Project, '--configuration', 'Release', '--runtime', 'win-x64',
        '--self-contained', 'true', '-p:DebugType=none') + $ExtraArgs + @('--output', $Output)
    # Out-Host keeps dotnet's output out of the function's return value.
    & dotnet @dotnetArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $Project (exit code $LASTEXITCODE)." }
}

# Publishes every component into a staging folder next to its target (same volume), and only then swaps them in.
# A swap is two renames, so a locked file makes it fail as a whole and the old install stays; if a later swap
# fails, the earlier ones are rolled back. Each component: @{ Name; Project; ExtraArgs; Target; ExeName }.
# Returns the paths of the published executables, in order.
function Publish-Components {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param([Parameter(Mandatory)][object[]]$Components)

    $exes = @($Components | ForEach-Object { Join-Path $_.Target $_.ExeName })
    $todo = @($Components | Where-Object { $PSCmdlet.ShouldProcess($_.Target, "Publish $($_.Name)") })
    if ($todo.Count -eq 0) { return $exes }

    foreach ($c in $todo) {
        $procName = [IO.Path]::GetFileNameWithoutExtension($c.ExeName)
        $running = @(Get-Process -Name $procName -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -and $_.Path.StartsWith($c.Target + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($running.Count -gt 0) { throw "$($c.ExeName) is running from $($c.Target) (PID $($running.Id -join ', ')). Stop it and run again." }
    }

    # Folders a previous interrupted run left behind. If the target itself is missing, its newest .old-* is the only
    # copy of the previous install: restore it first, so a failing publish below still leaves a working install.
    # The remaining .new-*/.old-* folders are removed (best effort).
    foreach ($c in $todo) {
        $parent = Split-Path -Parent $c.Target
        if (-not (Test-Path -LiteralPath $parent)) { continue }
        $pattern = '^' + [regex]::Escape((Split-Path -Leaf $c.Target)) + '\.(new|old)-[0-9a-f]{32}$'
        $leftovers = @(Get-ChildItem -LiteralPath $parent -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match $pattern })
        if (-not (Test-Path -LiteralPath $c.Target)) {
            $backup = $leftovers | Where-Object { $_.Name -match '\.old-' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if ($backup) {
                Rename-Item -LiteralPath $backup.FullName -NewName (Split-Path -Leaf $c.Target)
                Write-Warning "Restored the previous install of $($c.Name) from $($backup.FullName)."
                $leftovers = @($leftovers | Where-Object { $_.FullName -ne $backup.FullName })
            }
        }
        $leftovers |
            ForEach-Object {
                $leftover = $_.FullName
                try { Remove-Item -LiteralPath $leftover -Recurse -Force -ErrorAction Stop }
                catch { Write-Warning "Could not remove leftover folder ${leftover}: $($_.Exception.Message)" }
            }
    }

    $suffix = [guid]::NewGuid().ToString('N')
    $staged = @()     # @{ Component; Staging }
    $swapped = @()    # @{ Component; Old }
    try {
        foreach ($c in $todo) {
            $staging = "$($c.Target).new-$suffix"
            New-Item -ItemType Directory -Force -Path $staging | Out-Null
            $staged += @{ Component = $c; Staging = $staging }
            Write-Host "Publishing $($c.Name)..."
            Invoke-DotnetPublish -Project $c.Project -ExtraArgs $c.ExtraArgs -Output $staging
        }
        foreach ($s in $staged) {
            $target = $s.Component.Target
            $old = $null
            if (Test-Path -LiteralPath $target) {
                $old = "$target.old-$suffix"
                Rename-Item -LiteralPath $target -NewName (Split-Path -Leaf $old)   # fails whole when a file is in use
            }
            try { Rename-Item -LiteralPath $s.Staging -NewName (Split-Path -Leaf $target) }
            catch {
                if ($old) { Rename-Item -LiteralPath $old -NewName (Split-Path -Leaf $target) }
                throw
            }
            $s.Staging = $null
            $swapped += @{ Component = $s.Component; Old = $old }
        }
    }
    catch {
        foreach ($w in $swapped) {   # roll back what was already swapped
            $target = $w.Component.Target
            if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue }
            if ($w.Old) {
                try { Rename-Item -LiteralPath $w.Old -NewName (Split-Path -Leaf $target) -ErrorAction Stop }
                catch { Write-Warning "Rollback could not restore $target. The previous install is in $($w.Old): rename it back to $(Split-Path -Leaf $target) manually." }
            }
        }
        $swapped = @()
        throw
    }
    finally {
        foreach ($s in $staged) {
            if ($s.Staging -and (Test-Path -LiteralPath $s.Staging)) { Remove-Item -LiteralPath $s.Staging -Recurse -Force -ErrorAction SilentlyContinue }
        }
        foreach ($w in $swapped) {   # best effort: a leftover .old-* folder is harmless
            if ($w.Old -and (Test-Path -LiteralPath $w.Old)) { Remove-Item -LiteralPath $w.Old -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }
    return $exes
}

# Merges mcpServers.<ServerName> into a Claude Desktop config, keeping every other key. The entry is REPLACED (an
# existing cwd/type is dropped; an existing env is kept). Creates a timestamped backup of an existing file first
# and refuses to touch a file that is not a valid JSON object.
function Merge-ClaudeDesktopConfig {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$ExePath,
        [string]$ApiUrl,
        [string]$ServerName = 'football-manager',
        [switch]$ApiAutostart,
        [string]$NotesPath
    )

    $config = $null
    if (Test-Path -LiteralPath $Path) {
        $raw = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
        if ($raw -and $raw.Trim()) {
            try { $config = ConvertFrom-Json -InputObject $raw }
            catch { throw "$Path is not valid JSON; fix it or remove it and run again. ($($_.Exception.Message))" }
        }
    }
    if ($null -eq $config) { $config = New-Object PSObject }
    if ($config -isnot [System.Management.Automation.PSCustomObject]) { throw "$Path does not contain a JSON object at the top level." }

    if (-not $config.PSObject.Properties['mcpServers']) {
        $config | Add-Member -NotePropertyName mcpServers -NotePropertyValue (New-Object PSObject)
    }
    elseif ($config.mcpServers -isnot [System.Management.Automation.PSCustomObject]) {
        throw "'mcpServers' in $Path is not a JSON object; fix it and run again."
    }

    # Keep any env the user already set on the entry; MCPFM_API_URL is only touched when -ApiUrl is given.
    $envBlock = New-Object PSObject
    $existing = $config.mcpServers.PSObject.Properties[$ServerName]
    if ($existing -and $existing.Value -is [System.Management.Automation.PSCustomObject] -and
        $existing.Value.PSObject.Properties['env'] -and $existing.Value.env -is [System.Management.Automation.PSCustomObject]) {
        $envBlock = $existing.Value.env
    }
    if ($ApiUrl) { $envBlock | Add-Member -NotePropertyName MCPFM_API_URL -NotePropertyValue $ApiUrl -Force }
    if ($NotesPath) { $envBlock | Add-Member -NotePropertyName MCPFM_NOTES_PATH -NotePropertyValue $NotesPath -Force }
    if ($ApiAutostart) { $envBlock | Add-Member -NotePropertyName MCPFM_API_AUTOSTART -NotePropertyValue 'true' -Force }
    elseif ($envBlock.PSObject.Properties['MCPFM_API_AUTOSTART']) { $envBlock.PSObject.Properties.Remove('MCPFM_API_AUTOSTART') }

    $entry = [ordered]@{ command = $ExePath; args = @() }
    if (@($envBlock.PSObject.Properties).Count -gt 0) { $entry['env'] = $envBlock }
    $config.mcpServers | Add-Member -NotePropertyName $ServerName -NotePropertyValue ([PSCustomObject]$entry) -Force

    if (-not $PSCmdlet.ShouldProcess($Path, "Add '$ServerName' to Claude Desktop config")) { return }
    $dir = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    if (Test-Path -LiteralPath $Path) {
        $backup = "$Path.bak-$(Get-Date -Format 'yyyyMMddHHmmss')"
        Copy-Item -LiteralPath $Path -Destination $backup
        Write-Host "  Backup: $backup"
    }
    $json = $config | ConvertTo-Json -Depth 32
    [IO.File]::WriteAllText($Path, $json, (New-Object Text.UTF8Encoding($false)))
    Write-Host "  Updated: $Path"
}

function Get-ClaudeDesktopConfigPaths {
    $paths = @()
    if ($env:APPDATA) {
        $standard = Join-Path $env:APPDATA 'Claude\claude_desktop_config.json'
        # The standard file is created when its Claude folder exists (Claude Desktop is installed).
        if ((Test-Path -LiteralPath $standard) -or (Test-Path -LiteralPath (Split-Path -Parent $standard))) { $paths += $standard }
    }
    if ($env:LOCALAPPDATA) {
        # Microsoft Store (MSIX) installs read a virtualized copy of the config.
        $paths += @(Get-ChildItem -Path (Join-Path $env:LOCALAPPDATA 'Packages\Claude_*\LocalCache\Roaming\Claude\claude_desktop_config.json') -ErrorAction SilentlyContinue |
            ForEach-Object { $_.FullName })
    }
    return $paths
}

function Register-ClaudeCode {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory)][string]$ExePath,
        [string]$ApiUrl,
        [string]$ServerName = 'football-manager',
        [switch]$ApiAutostart,
        [string]$NotesPath
    )
    if (-not (Get-Command claude -ErrorAction SilentlyContinue)) {
        Write-Warning "The 'claude' CLI was not found; skipping Claude Code. Install it, or run:`n  claude mcp add --scope user $ServerName -- `"$ExePath`""
        return
    }
    if (-not $PSCmdlet.ShouldProcess('Claude Code (user scope)', "Register '$ServerName' -> $ExePath")) { return }
    # 'add' fails when the name exists, so remove first. When it is not registered, 'remove' writes to stderr, which
    # Windows PowerShell 5.1 turns into a terminating error under 'Stop'; isolate it and ignore the result.
    $eap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & claude mcp remove $ServerName --scope user 2>&1 | Out-Null }
    finally { $ErrorActionPreference = $eap }
    $addArgs = @('mcp', 'add', '--scope', 'user', $ServerName)
    if ($ApiUrl) { $addArgs += @('-e', "MCPFM_API_URL=$ApiUrl") }
    if ($NotesPath) { $addArgs += @('-e', "MCPFM_NOTES_PATH=$NotesPath") }
    if ($ApiAutostart) { $addArgs += @('-e', 'MCPFM_API_AUTOSTART=true') }
    $addArgs += @('--', $ExePath)
    & claude @addArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "claude mcp add failed (exit code $LASTEXITCODE)." }
}

function Invoke-Publish {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'The .NET SDK (dotnet) was not found in PATH.' }
    $root = Get-RepoRoot
    $dest = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($Destination)
    $apiDir = Join-Path $dest 'Api'

    $exes = Publish-Components -WhatIf:$WhatIfPreference -Components @(
        @{ Name = 'MCP server'; Project = (Join-Path $root 'src\McpServer\McpServer.csproj'); Target = (Join-Path $dest 'McpServer'); ExeName = 'McpServer.exe'
           ExtraArgs = @('-p:PublishSingleFile=true', '-p:EnableCompressionInSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true') },
        @{ Name = 'API'; Project = (Join-Path $root 'src\FootballManager\FootballManager.Api\FootballManager.Api.csproj'); Target = $apiDir; ExeName = 'FootballManager.Api.exe'
           ExtraArgs = @() }
    )
    $mcpExe = $exes[0]
    $apiExe = $exes[1]

    # The start script (port 5120, the one the MCP server expects) is the same one the release zip ships.
    $startScript = Join-Path $apiDir 'Iniciar-API.cmd'
    if ($PSCmdlet.ShouldProcess($startScript, 'Write the API start script')) {
        Copy-Item -LiteralPath (Join-Path $root '.github\release\Iniciar-API.cmd') -Destination $startScript -Force
    }

    if ($Register) {
        Register-ClaudeCode -ExePath $mcpExe -ApiUrl $ApiUrl -ApiAutostart:(-not $NoApiAutostart) -NotesPath $NotesPath -WhatIf:$WhatIfPreference
        $configs = @(Get-ClaudeDesktopConfigPaths)
        if ($configs.Count -eq 0) { Write-Host 'Claude Desktop config folder not found; skipping Claude Desktop.' }
        foreach ($config in $configs) {
            Write-Host "Claude Desktop: $config"
            Merge-ClaudeDesktopConfig -Path $config -ExePath $mcpExe -ApiUrl $ApiUrl -ApiAutostart:(-not $NoApiAutostart) -NotesPath $NotesPath -WhatIf:$WhatIfPreference
        }
        if ($configs.Count -gt 0) { Write-Host 'Fully quit Claude Desktop (tray icon) and reopen it to load the server.' }
    }

    Write-Host ''
    Write-Host "MCP server: $mcpExe"
    Write-Host "API:        $startScript   (start it with this script, not the .exe; http://localhost:5120/health)"
    Write-Host "            With -Register the MCP server starts the API by itself when it isn't running (MCPFM_API_AUTOSTART=true); registered by hand, set that variable or run the script above."
    if (-not $Register) { Write-Host "Register it with: claude mcp add --scope user football-manager -- `"$mcpExe`"  (or re-run with -Register)" }

    [PSCustomObject]@{ McpServerExe = $mcpExe; ApiExe = $apiExe; ApiStartScript = $startScript; Destination = $dest }
}

# Dot-sourcing the file (e.g. to test Merge-ClaudeDesktopConfig) only loads the functions.
if ($MyInvocation.InvocationName -ne '.') { Invoke-Publish }
