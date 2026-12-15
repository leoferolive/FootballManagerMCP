#Requires -Version 5.1
<#
.SYNOPSIS
  One-command setup for MCPFM: checks the prerequisites, builds and installs the game plugin, publishes the MCP
  server and API, and registers the MCP server with Claude Code and Claude Desktop.

.DESCRIPTION
  Steps (each one is reported; a step that cannot run is skipped with the reason and what to do):
    1. Prerequisites: .NET 10 SDK, and at least one enabled NuGet source (without one the plugin build fails with
       NU1100; the script offers to enable a disabled nuget.org source under its own name, or to add
       https://api.nuget.org/v3/index.json as 'nuget.org'; if declined or it fails, it is reported as pending).
    2. Finds Football Manager 27: -GameDir, else Steam (app 4530370: registry + libraryfolders.vdf, then the
       'Football Manager 27*' folders of every library), else Epic.
    3. Diagnoses BepInEx in the game folder: winhttp.dll + doorstop_config.ini, BepInEx\core and the interop
       assemblies BepInEx generates on the first launch. Any BepInEx 6 IL2CPP build works (be.785, be.791...).
       The script does not install BepInEx; when it is missing it says which README step to follow.
    4. Builds the plugin (the game must be CLOSED: it refuses to deploy while fm.exe runs from the game folder) and
       copies FootballManager.Plugin.dll to BepInEx\plugins\MCPFM. Only that copy is elevated (UAC prompt), and only
       when the game folder is not writable as the current user.
    5. Calls scripts\publish.ps1: publishes the MCP server and API to -Destination and, unless -NoRegister,
       registers the server in Claude Code (user scope) and Claude Desktop.

  -Uninstall reverses it: removes the plugin folder, the 'football-manager' registrations and the published
  McpServer/Api folders. BepInEx, the .NET SDK and the NuGet source are left alone.

  Exit code 1 when items are pending (a step could not run), 0 otherwise and always for -WhatIf.
  Supports -WhatIf: detection and diagnosis still run (they only read); nothing is built, copied, added or registered.
  Returns an object with what was found and done.

.PARAMETER GameDir
  The Football Manager 27 folder (the one with fm.exe). Default: detected.

.PARAMETER Destination
  Where the MCP server and API are published (passed to publish.ps1). Default: %LOCALAPPDATA%\MCPFM.

.PARAMETER ApiUrl
  Value for MCPFM_API_URL, only needed when the API is not on http://localhost:5120.

.PARAMETER NotesPath
  Value for MCPFM_NOTES_PATH, the folder of the career notes tools (e.g. "<GameDir>\Save"). Passed to publish.ps1.
  Without it the notes tools answer that they are not configured.

.PARAMETER NoApiAutostart
  Do not set MCPFM_API_AUTOSTART=true when registering: the API then has to be started by hand (Iniciar-API.cmd).

.PARAMETER NoRegister
  Do not register the MCP server in Claude Code / Claude Desktop.

.PARAMETER SkipPlugin
  Do not build or install the plugin (only the MCP server and API).

.PARAMETER SkipServer
  Do not publish the MCP server and API (only the plugin).

.PARAMETER Force
  Do not ask before enabling or adding the nuget.org source.

.PARAMETER Uninstall
  Remove what this script installed (see DESCRIPTION).

.EXAMPLE
  .\scripts\install.ps1 -WhatIf

.EXAMPLE
  .\scripts\install.ps1

.EXAMPLE
  .\scripts\install.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Football Manager 27" -ApiUrl http://localhost:5200

.EXAMPLE
  .\scripts\install.ps1 -Uninstall
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$GameDir,
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'MCPFM'),
    [string]$ApiUrl,
    [string]$NotesPath,
    [switch]$NoApiAutostart,
    [switch]$NoRegister,
    [switch]$SkipPlugin,
    [switch]$SkipServer,
    [switch]$Force,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'

$script:SteamAppId = '4530370'
$script:ServerName = 'football-manager'
$script:NuGetUrl = 'https://api.nuget.org/v3/index.json'

function Get-RepoRoot { Split-Path -Parent $PSScriptRoot }

function Write-Step {
    param([string]$Message)
    Write-Host ''
    Write-Host "==> $Message" -ForegroundColor Cyan
}

# ---------------------------------------------------------------- prerequisites

# Returns the SDKs `dotnet --list-sdks` reports (version strings); throws when dotnet is missing.
function Get-DotnetSdk {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw 'The .NET SDK (dotnet) was not found in PATH. Install the .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0'
    }
    $out = @(& dotnet --list-sdks)
    return @($out | ForEach-Object { if ($_ -match '^(\d+\.\d+\.\d+\S*)') { $Matches[1] } })
}

# `--format Short` prints 'E <url>' / 'D <url>' (enabled/disabled) and is not localized, unlike the default output.
# `--format Detailed` is localized but its shape is stable ('  1.  <name> [<state>]' then the URL on the next line);
# it is only used to learn the NAME of each source (needed by `dotnet nuget enable source <name>`), matched by URL.
# Runs from the repo root so the NuGet.config hierarchy is the one the build sees. NuGet itself may create the default
# user NuGet.Config when listing sources.
function Get-NuGetSource {
    Push-Location (Get-RepoRoot)
    try {
        $lines = @(& dotnet nuget list source --format Short)
        $detailed = @(& dotnet nuget list source --format Detailed)
    }
    finally { Pop-Location }
    $names = @{}
    for ($i = 0; $i -lt $detailed.Count - 1; $i++) {
        if ($detailed[$i] -match '^\s*\d+\.\s+(.+?)\s+\[[^\]]*\]\s*$') {
            $name = $Matches[1]
            $url = "$($detailed[$i + 1])".Trim()
            if ($url -and -not $names.ContainsKey($url)) { $names[$url] = $name }
        }
    }
    return @($lines | Where-Object { $_ -match '^[ED]\s+\S' } | ForEach-Object {
        $url = ($_ -replace '^[ED]\s+', '').Trim()
        [PSCustomObject]@{ Enabled = ($_ -match '^E'); Url = $url; Name = $names[$url] }
    })
}

# Needs an ENABLED nuget.org source (the plugin build restores Microsoft.NETCore.App.Ref from it). A disabled one is
# enabled by its own name (it may be registered as e.g. "Official"); otherwise, or when enabling fails, it is added.
# Never throws: returns $null when the source is in place, or the manual command to run when it is still missing
# (-WhatIf, declined, or dotnet failed), so the caller records it as pending and the rest of the install goes on.
function Confirm-NuGetSource {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param([switch]$Force)

    $sources = @(Get-NuGetSource)
    $official = @($sources | Where-Object { $_.Url -match 'api\.nuget\.org' })
    $enabled = @($official | Where-Object Enabled)
    if ($enabled.Count -gt 0) { Write-Host "NuGet: nuget.org enabled ($($enabled[0].Url))"; return $null }

    $disabledSource = @($official | Where-Object { $_.Name } | Select-Object -First 1)
    $disabled = $official.Count -gt 0
    $sourceName = if ($disabledSource.Count -gt 0) { $disabledSource[0].Name } else { 'nuget.org' }
    $why = if ($disabled) { "the nuget.org source ('$sourceName') is disabled" } elseif ($sources.Count -gt 0) { 'no nuget.org source is configured' } else { 'no NuGet source is configured' }
    $manual = if ($disabled) { "dotnet nuget enable source `"$sourceName`"" } else { "dotnet nuget add source $script:NuGetUrl -n nuget.org" }
    Write-Warning "NuGet: $why, so the plugin build can fail with NU1100."
    $action = if ($disabled) { "Enable source '$sourceName'" } else { "Add source nuget.org ($script:NuGetUrl)" }
    if (-not $PSCmdlet.ShouldProcess('NuGet user config', $action)) { return $manual }
    if (-not $Force) {
        $ok = $false
        try { $ok = $PSCmdlet.ShouldContinue("$action ($script:NuGetUrl)?", 'NuGet') } catch { $ok = $false }
        if (-not $ok) { Write-Warning "NuGet source left unchanged (pass -Force to allow it). Run: $manual"; return $manual }
    }
    $done = $false
    if ($disabled) {
        & dotnet nuget enable source $sourceName | Out-Host
        $done = ($LASTEXITCODE -eq 0)
    }
    if (-not $done) {
        # A disabled source already uses the nuget.org URL, so adding it under another name would fail: only add
        # when no source with that URL exists.
        if (-not $disabled) {
            & dotnet nuget add source $script:NuGetUrl -n nuget.org | Out-Host
            $done = ($LASTEXITCODE -eq 0)
        }
        if (-not $done) { Write-Warning "Could not configure the NuGet source (exit code $LASTEXITCODE). Run: $manual"; return $manual }
    }
    return $null
}

# ---------------------------------------------------------------- game detection

# Steam library roots: registry + libraryfolders.vdf (same detection as the user's Fix-FM.ps1).
function Get-SteamLibraryPath {
    $roots = New-Object System.Collections.Generic.List[string]
    foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam') {
        $item = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
        if ($item.SteamPath) { $roots.Add(($item.SteamPath -replace '/', '\')) }
        if ($item.InstallPath) { $roots.Add($item.InstallPath) }
    }
    $roots.Add("${env:ProgramFiles(x86)}\Steam")
    $roots.Add("$env:ProgramFiles\Steam")

    $libraries = New-Object System.Collections.Generic.List[string]
    foreach ($root in $roots) {
        $libraries.Add($root)
        $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (-not (Test-Path -LiteralPath $vdf)) { continue }
        foreach ($line in (Get-Content -LiteralPath $vdf)) {
            # The extra parentheses keep the comma of -replace from becoming an argument separator of Add().
            if ($line -match '"path"\s+"(.+?)"') { $libraries.Add(($Matches[1] -replace '\\\\', '\')) }
        }
    }
    return @($libraries | Where-Object { $_ } | Sort-Object -Unique)
}

# Returns @{ Path; Source } or $null. Order: appmanifest of app 4530370 in each Steam library, then any
# 'Football Manager 27*' folder under steamapps\common (the highest number wins), then Epic Games.
function Find-GameDir {
    foreach ($lib in (Get-SteamLibraryPath)) {
        $manifest = Join-Path $lib "steamapps\appmanifest_$script:SteamAppId.acf"
        if (Test-Path -LiteralPath $manifest) {
            $m = Select-String -LiteralPath $manifest -Pattern '"installdir"\s+"(.+?)"' | Select-Object -First 1
            if ($m) {
                $dir = Join-Path $lib "steamapps\common\$($m.Matches[0].Groups[1].Value)"
                if (Test-Path -LiteralPath (Join-Path $dir 'fm.exe')) { return [PSCustomObject]@{ Path = $dir; Source = "Steam app $script:SteamAppId ($lib)" } }
            }
        }
    }
    $candidates = New-Object System.Collections.Generic.List[object]
    foreach ($lib in (Get-SteamLibraryPath)) {
        $common = Join-Path $lib 'steamapps\common'
        if (Test-Path -LiteralPath $common -PathType Container) {
            Get-ChildItem -LiteralPath $common -Directory -Filter 'Football Manager 27*' -ErrorAction SilentlyContinue |
                ForEach-Object { $candidates.Add([PSCustomObject]@{ Path = $_.FullName; Source = "Steam library folder ($lib)" }) }
        }
    }
    foreach ($pf in @($env:ProgramFiles, ${env:ProgramFiles(x86)}) | Where-Object { $_ }) {
        $epic = Join-Path $pf 'Epic Games'
        if (Test-Path -LiteralPath $epic -PathType Container) {
            Get-ChildItem -LiteralPath $epic -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match '^Football\s?Manager\s?27' } |
                ForEach-Object { $candidates.Add([PSCustomObject]@{ Path = $_.FullName; Source = 'Epic Games' }) }
        }
    }
    return $candidates | Where-Object { Test-Path -LiteralPath (Join-Path $_.Path 'fm.exe') } | Sort-Object @{ e = { if ($_.Source -like 'Steam*') { 0 } else { 1 } } }, @{ e = { Split-Path -Leaf $_.Path }; Descending = $true } | Select-Object -First 1
}

# Checks the BepInEx files the plugin build and the loader need. Version comes from the first line of LogOutput.log.
function Get-BepInExStatus {
    param([Parameter(Mandatory)][string]$GameDir)

    $required = [ordered]@{
        'winhttp.dll (Doorstop loader)'     = 'winhttp.dll'
        'doorstop_config.ini'               = 'doorstop_config.ini'
        'BepInEx\core\BepInEx.Core.dll'     = 'BepInEx\core\BepInEx.Core.dll'
        'BepInEx\core\BepInEx.Unity.IL2CPP.dll' = 'BepInEx\core\BepInEx.Unity.IL2CPP.dll'
        'BepInEx\core\Il2CppInterop.Runtime.dll' = 'BepInEx\core\Il2CppInterop.Runtime.dll'
        'BepInEx\interop\Il2Cppmscorlib.dll (generated on the first launch)' = 'BepInEx\interop\Il2Cppmscorlib.dll'
        'BepInEx\interop\FM.GamePlugin.dll (generated on the first launch)'  = 'BepInEx\interop\FM.GamePlugin.dll'
    }
    $checks = @($required.GetEnumerator() | ForEach-Object {
        [PSCustomObject]@{ Name = $_.Key; Present = (Test-Path -LiteralPath (Join-Path $GameDir $_.Value)) }
    })
    $version = $null
    $log = Join-Path $GameDir 'BepInEx\LogOutput.log'
    if (Test-Path -LiteralPath $log) {
        $first = Get-Content -LiteralPath $log -TotalCount 3 -ErrorAction SilentlyContinue | Where-Object { $_ -match 'BepInEx\s+(\S+)\s+-\s+' } | Select-Object -First 1
        if ($first -match 'BepInEx\s+(\S+)\s+-\s+') { $version = $Matches[1] }
    }
    $missing = @($checks | Where-Object { -not $_.Present })
    $hint = $null
    if ($missing.Count -gt 0) {
        $loaderMissing = @($missing | Where-Object { $_.Name -match '^(winhttp|doorstop|BepInEx\\core)' }).Count -gt 0
        $hint = if ($loaderMissing) { 'BepInEx 6 (IL2CPP build) is not installed in the game folder: follow README step 1, then step 2.' }
                else { 'The interop assemblies were not generated yet: open the game once with BepInEx and wait for the main menu (README step 2).' }
    }
    [PSCustomObject]@{ Ready = ($missing.Count -eq 0); Version = $version; Checks = $checks; Hint = $hint }
}

# fm.exe processes running from the game folder. A process whose path cannot be read counts as running (safe side).
function Get-GameProcess {
    param([Parameter(Mandatory)][string]$GameDir)
    $prefix = $GameDir.TrimEnd('\') + '\'
    return @(Get-Process -Name fm -ErrorAction SilentlyContinue |
        Where-Object { -not $_.Path -or $_.Path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) })
}

# publish.ps1 has a param block: dot-sourcing it sets $Destination/$Register/$ApiUrl in the CALLING scope, so it is
# only ever dot-sourced inside small functions like this one. It brings Get-ClaudeDesktopConfigPaths.
function Get-DesktopConfigPath {
    . (Join-Path $PSScriptRoot 'publish.ps1')
    return @(Get-ClaudeDesktopConfigPaths)
}

# GET only; never throws.
function Test-Endpoint {
    param([Parameter(Mandatory)][string]$Url)
    try {
        $r = Invoke-WebRequest -Uri $Url -Method Get -UseBasicParsing -TimeoutSec 3
        return [PSCustomObject]@{ Url = $Url; Ok = ($r.StatusCode -eq 200); Detail = "HTTP $($r.StatusCode)" }
    }
    catch { return [PSCustomObject]@{ Url = $Url; Ok = $false; Detail = $_.Exception.Message } }
}

# ---------------------------------------------------------------- file operations

function Test-Administrator {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Runs Copy/Remove on the game folder as the current user; only when that is denied, repeats just that operation in
# an elevated PowerShell (UAC prompt). Paths travel inside an -EncodedCommand, never as extra arguments; the elevated
# body writes its error to a log file that is shown here. Copy is atomic: <file>.new, hash check, then move over the
# target, so a failed copy never leaves a half-written plugin.
function Invoke-GameFileOperation {
    param(
        [Parameter(Mandatory)][ValidateSet('Copy', 'Remove')][string]$Operation,
        [Parameter(Mandatory)][string]$Path,
        [string]$Destination
    )
    $do = {
        param($op, $p, $d)
        if ($op -eq 'Copy') {
            New-Item -ItemType Directory -Force -Path $d | Out-Null
            $leaf = Split-Path -Leaf $p
            $tmp = Join-Path $d "$leaf.new"
            try {
                Copy-Item -LiteralPath $p -Destination $tmp -Force -ErrorAction Stop
                if ((Get-FileHash -LiteralPath $p).Hash -ne (Get-FileHash -LiteralPath $tmp).Hash) { throw "Copy of $leaf is corrupt (hash mismatch)." }
                Move-Item -LiteralPath $tmp -Destination (Join-Path $d $leaf) -Force -ErrorAction Stop
            }
            finally { if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue } }
        }
        elseif (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force -ErrorAction Stop }
    }
    try { & $do $Operation $Path $Destination; return }
    catch {
        $denied = $_.Exception -is [UnauthorizedAccessException] -or $_.Exception.InnerException -is [UnauthorizedAccessException]
        if (-not $denied) { throw }
    }

    if (Test-Administrator) { throw "Access denied writing to the game folder even as administrator: is the game or an antivirus holding the file? ($Path)" }
    Write-Warning 'The game folder needs administrator rights: approve the UAC prompt (only the file operation is elevated).'
    $q = { param($s) "'" + ($s -replace "'", "''") + "'" }
    $log = Join-Path ([IO.Path]::GetTempPath()) ("mcpfm-elevated-" + [guid]::NewGuid().ToString('N') + '.log')
    $body = "`$ErrorActionPreference='Stop'; `$log=$(& $q $log); try { `$op='$Operation'; `$p=$(& $q $Path); `$d=$(& $q $Destination); & {$do} `$op `$p `$d } catch { (`$_ | Out-String) | Set-Content -LiteralPath `$log; exit 1 }"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($body))
    try {
        $proc = Start-Process -FilePath (Get-PowerShellExe) -Verb RunAs -Wait -PassThru -WindowStyle Hidden `
            -ArgumentList @('-NoProfile', '-NonInteractive', '-EncodedCommand', $encoded)
        if ($proc.ExitCode -ne 0) {
            $reason = if (Test-Path -LiteralPath $log) { (Get-Content -LiteralPath $log -Raw).Trim() } else { 'no error details (was the UAC prompt cancelled?)' }
            throw "The elevated $Operation failed (exit code $($proc.ExitCode)): $reason"
        }
    }
    finally { if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue } }
}

# The PowerShell executable for the elevated child: the one of the running edition ($PSHOME has powershell.exe in
# Windows PowerShell, pwsh.exe in PowerShell 7), falling back to the Windows PowerShell that ships with Windows.
function Get-PowerShellExe {
    foreach ($name in 'powershell.exe', 'pwsh.exe') {
        $candidate = Join-Path $PSHOME $name
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    return Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
}

# ---------------------------------------------------------------- plugin

function Install-Plugin {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param([Parameter(Mandatory)][string]$GameDir)

    $root = Get-RepoRoot
    $project = Join-Path $root 'src\Plugin\FootballManager.Plugin\FootballManager.Plugin.csproj'
    $target = Join-Path $GameDir 'BepInEx\plugins\MCPFM'
    if (-not $PSCmdlet.ShouldProcess($target, 'Build the plugin and copy FootballManager.Plugin.dll')) { return $false }

    $staging = Join-Path ([IO.Path]::GetTempPath()) ("mcpfm-plugin-" + [guid]::NewGuid().ToString('N'))
    try {
        Write-Host 'Building the plugin...'
        # SkipDeploy: the project's own deploy step is not used; the copy below handles a protected game folder.
        & dotnet build $project --configuration Release "-p:FM27Dir=$($GameDir.TrimEnd('\'))" '-p:SkipDeploy=true' --output $staging | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "dotnet build failed for the plugin (exit code $LASTEXITCODE). If it is NU1100, add the NuGet source (see above)." }
        $dll = Join-Path $staging 'FootballManager.Plugin.dll'
        if (-not (Test-Path -LiteralPath $dll)) { throw "The build did not produce $dll." }
        Write-Host "Installing to $target"
        Invoke-GameFileOperation -Operation Copy -Path $dll -Destination $target
        $installed = Join-Path $target 'FootballManager.Plugin.dll'
        if ((Get-FileHash -LiteralPath $dll).Hash -ne (Get-FileHash -LiteralPath $installed).Hash) { throw "$installed does not match the build output." }
    }
    finally {
        if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue }
    }
    return $true
}

# ---------------------------------------------------------------- uninstall

# Removes mcpServers.<ServerName> from a Claude Desktop config (backup first, other keys kept).
function Remove-ClaudeDesktopEntry {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory)][string]$Path,
        [string]$ServerName = 'football-manager'
    )
    if (-not (Test-Path -LiteralPath $Path)) { return }
    $raw = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
    if (-not $raw -or -not $raw.Trim()) { return }
    try { $config = ConvertFrom-Json -InputObject $raw }
    catch { throw "$Path is not valid JSON; fix it or remove the entry by hand. ($($_.Exception.Message))" }
    if ($config -isnot [System.Management.Automation.PSCustomObject] -or -not $config.PSObject.Properties['mcpServers'] -or
        $config.mcpServers -isnot [System.Management.Automation.PSCustomObject] -or -not $config.mcpServers.PSObject.Properties[$ServerName]) {
        Write-Host "  '$ServerName' is not in $Path"
        return
    }
    if (-not $PSCmdlet.ShouldProcess($Path, "Remove '$ServerName' from Claude Desktop config")) { return }
    $backup = "$Path.bak-$(Get-Date -Format 'yyyyMMddHHmmss')"
    Copy-Item -LiteralPath $Path -Destination $backup
    Write-Host "  Backup: $backup"
    $config.mcpServers.PSObject.Properties.Remove($ServerName)
    [IO.File]::WriteAllText($Path, ($config | ConvertTo-Json -Depth 32), (New-Object Text.UTF8Encoding($false)))
    Write-Host "  Updated: $Path"
}

# Returns @{ Pending } (items it could not do). Honours -SkipPlugin / -SkipServer / -NoRegister.
function Invoke-Uninstall {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param([string]$GameRoot, [Parameter(Mandatory)][string]$InstallDir)

    $pending = New-Object System.Collections.Generic.List[string]

    Write-Step 'Plugin'
    if ($SkipPlugin) { Write-Host 'Skipped (-SkipPlugin).' }
    elseif ($GameRoot) {
        $plugin = Join-Path $GameRoot 'BepInEx\plugins\MCPFM'
        if (Test-Path -LiteralPath $plugin) {
            if ((Get-GameProcess -GameDir $GameRoot).Count -gt 0) {
                Write-Warning 'Football Manager is running with the plugin loaded (the game locks it): the plugin folder is NOT removed. Close the game and run -Uninstall again.'
                $pending.Add('Plugin: close the game and run -Uninstall again.')
            }
            elseif ($PSCmdlet.ShouldProcess($plugin, 'Remove the plugin folder')) {
                Invoke-GameFileOperation -Operation Remove -Path $plugin
                Write-Host "Removed $plugin"
            }
        }
        else { Write-Host "Plugin not installed ($plugin)." }
    }
    else { Write-Host 'Game folder not found; plugin skipped.' }

    Write-Step 'Claude registrations'
    if ($NoRegister) { Write-Host 'Skipped (-NoRegister).' }
    else {
        if (Get-Command claude -ErrorAction SilentlyContinue) {
            if ($PSCmdlet.ShouldProcess('Claude Code (user scope)', "Remove '$script:ServerName'")) {
                $eap = $ErrorActionPreference
                $ErrorActionPreference = 'Continue'   # 'remove' of a missing name writes to stderr
                try { & claude mcp remove $script:ServerName --scope user 2>&1 | Out-Null }
                finally { $ErrorActionPreference = $eap }
                if ($LASTEXITCODE -eq 0) { Write-Host "Removed '$script:ServerName' from Claude Code." }
                else { Write-Host "'$script:ServerName' was not registered in Claude Code (claude exit code $LASTEXITCODE)." }
            }
        }
        else { Write-Warning "The 'claude' CLI was not found; skipping Claude Code." }
        foreach ($config in @(Get-DesktopConfigPath)) {
            Write-Host "Claude Desktop: $config"
            Remove-ClaudeDesktopEntry -Path $config -ServerName $script:ServerName -WhatIf:$WhatIfPreference
        }
    }

    Write-Step 'Published files'
    if ($SkipServer) { Write-Host 'Skipped (-SkipServer).' }
    else {
        foreach ($sub in @(@('McpServer', 'McpServer'), @('Api', 'FootballManager.Api'))) {
            $dir = Join-Path $InstallDir $sub[0]
            if (-not (Test-Path -LiteralPath $dir)) { Write-Host "Not published ($dir)."; continue }
            $running = @(Get-Process -Name $sub[1] -ErrorAction SilentlyContinue |
                Where-Object { $_.Path -and $_.Path.StartsWith($dir + '\', [StringComparison]::OrdinalIgnoreCase) })
            if ($running.Count -gt 0) {
                Write-Warning "$($sub[1]).exe is running from $dir (PID $($running.Id -join ', ')); not removed. Stop it and run -Uninstall again."
                $pending.Add("$($sub[1]).exe is running: stop it and run -Uninstall again.")
                continue
            }
            if ($PSCmdlet.ShouldProcess($dir, 'Remove')) { Remove-Item -LiteralPath $dir -Recurse -Force; Write-Host "Removed $dir" }
        }
        # Folders an interrupted publish.ps1 run left behind (<name>.new-<guid> / <name>.old-<guid>).
        if (Test-Path -LiteralPath $InstallDir) {
            Get-ChildItem -LiteralPath $InstallDir -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match '^(McpServer|Api)\.(new|old)-[0-9a-f]{32}$' } | ForEach-Object {
                    if ($PSCmdlet.ShouldProcess($_.FullName, 'Remove leftover')) { Remove-Item -LiteralPath $_.FullName -Recurse -Force; Write-Host "Removed leftover $($_.FullName)" }
                }
        }
        if ((Test-Path -LiteralPath $InstallDir) -and -not (Get-ChildItem -LiteralPath $InstallDir -Force) -and $PSCmdlet.ShouldProcess($InstallDir, 'Remove the empty folder')) {
            Remove-Item -LiteralPath $InstallDir -Force
        }
    }
    Write-Host ''
    Write-Host 'BepInEx, the .NET SDK and the NuGet source are left in place. Fully quit Claude Desktop (tray icon) and reopen it.'
    if ($pending.Count -gt 0) { $pending | ForEach-Object { Write-Warning "Pending: $_" } }
    [PSCustomObject]@{ Pending = @($pending) }
}

# ---------------------------------------------------------------- main

function Test-ClaudeRegistration {
    $code = $false
    if (Get-Command claude -ErrorAction SilentlyContinue) {
        $eap = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try { & claude mcp get $script:ServerName 2>&1 | Out-Null; $code = ($LASTEXITCODE -eq 0) }
        finally { $ErrorActionPreference = $eap }
    }
    $desktop = @(Get-DesktopConfigPath | Where-Object {
        (Test-Path -LiteralPath $_) -and ((Get-Content -LiteralPath $_ -Raw -Encoding UTF8) -match [regex]::Escape("`"$script:ServerName`""))
    })
    [PSCustomObject]@{ ClaudeCode = $code; ClaudeDesktop = ($desktop.Count -gt 0) }
}

function Invoke-Install {
    $dest = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($Destination)
    $pending = New-Object System.Collections.Generic.List[string]
    $result = [ordered]@{
        GameDir = $null; GameSource = $null; BepInExVersion = $null; BepInExReady = $false
        PluginInstalled = $false; ServerPublished = $false; RegisteredClaudeCode = $false; RegisteredClaudeDesktop = $false
        ApiHealth = $null; PluginStatus = $null; Pending = @()
    }

    Write-Step 'Prerequisites'
    $sdks = @(Get-DotnetSdk)
    if (-not ($sdks | Where-Object { $_ -match '^10\.' })) {
        throw ".NET 10 SDK not found (installed: $(if ($sdks) { $sdks -join ', ' } else { 'none' })). Install it: https://dotnet.microsoft.com/download/dotnet/10.0"
    }
    Write-Host ".NET SDK: $(($sdks | Where-Object { $_ -match '^10\.' } | Select-Object -Last 1))"
    $nugetFix = Confirm-NuGetSource -Force:$Force -WhatIf:$WhatIfPreference
    if ($nugetFix) { $pending.Add("NuGet: the plugin build needs an enabled nuget.org source ($script:NuGetUrl). Run: $nugetFix") }

    $game = $null
    if (-not $SkipPlugin) {
        Write-Step 'Football Manager 27'
        if ($GameDir) {
            $full = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($GameDir).TrimEnd('\')
            if (-not (Test-Path -LiteralPath (Join-Path $full 'fm.exe'))) { throw "-GameDir '$full' has no fm.exe: pass the folder that contains it." }
            $game = [PSCustomObject]@{ Path = $full; Source = '-GameDir' }
        }
        else { $game = Find-GameDir }
        if (-not $game) {
            Write-Warning 'Football Manager 27 was not found (Steam app 4530370 / Epic). Pass -GameDir "<folder with fm.exe>". The plugin step is skipped.'
            $pending.Add('Plugin: game folder not found (re-run with -GameDir).')
        }
        else {
            $result.GameDir = $game.Path; $result.GameSource = $game.Source
            Write-Host "Game: $($game.Path)   [$($game.Source)]"
        }
    }

    if ($game) {
        Write-Step 'BepInEx'
        $bep = Get-BepInExStatus -GameDir $game.Path
        $result.BepInExVersion = $bep.Version; $result.BepInExReady = $bep.Ready
        foreach ($c in $bep.Checks) { Write-Host ("  [{0}] {1}" -f $(if ($c.Present) { 'ok' } else { '--' }), $c.Name) }
        Write-Host "Version: $(if ($bep.Version) { $bep.Version } else { 'unknown (no BepInEx\LogOutput.log yet)' })"
        if (-not $bep.Ready) {
            Write-Warning "$($bep.Hint) The plugin step is skipped."
            $pending.Add("Plugin: $($bep.Hint)")
        }
        else {
            Write-Step 'Plugin'
            $running = @(Get-GameProcess -GameDir $game.Path)
            if ($running.Count -gt 0) {
                Write-Warning "Football Manager is running (fm.exe PID $($running.Id -join ', ')): the game locks the plugin, so it will not be built or copied. Close the game (save first) and run this script again."
                $pending.Add('Plugin: close the game and run again.')
            }
            else {
                try { $result.PluginInstalled = [bool](Install-Plugin -GameDir $game.Path -WhatIf:$WhatIfPreference) }
                catch {
                    Write-Warning "Plugin step failed: $($_.Exception.Message)"
                    $pending.Add("Plugin: $($_.Exception.Message)")
                }
            }
        }
    }

    if (-not $SkipServer) {
        Write-Step 'MCP server and API (publish.ps1)'
        $publishArgs = @{ Destination = $dest; Register = (-not $NoRegister); WhatIf = $WhatIfPreference }
        if ($ApiUrl) { $publishArgs['ApiUrl'] = $ApiUrl }
        if ($NotesPath) { $publishArgs['NotesPath'] = $NotesPath }
        if ($NoApiAutostart) { $publishArgs['NoApiAutostart'] = $true }
        $published = & (Join-Path $PSScriptRoot 'publish.ps1') @publishArgs
        if ($published) {
            $result.ServerPublished = -not $WhatIfPreference
            $result['Publish'] = $published
        }
        if (-not $WhatIfPreference -and -not $NoRegister) {
            $reg = Test-ClaudeRegistration
            $result.RegisteredClaudeCode = $reg.ClaudeCode; $result.RegisteredClaudeDesktop = $reg.ClaudeDesktop
            if (-not ($reg.ClaudeCode -or $reg.ClaudeDesktop)) { $pending.Add("Register the MCP server by hand: claude mcp add --scope user $script:ServerName -- `"$($published.McpServerExe)`"") }
        }
    }

    Write-Step 'Summary'
    $base = if ($ApiUrl) { $ApiUrl.TrimEnd('/') } else { 'http://localhost:5120' }
    $api = Test-Endpoint -Url "$base/health"
    $plug = Test-Endpoint -Url 'http://localhost:5121/status'
    $result.ApiHealth = $api; $result.PluginStatus = $plug
    Write-Host ("API    {0}: {1}{2}" -f $api.Url, $(if ($api.Ok) { 'up' } else { 'not responding' }), $(if ($api.Ok) { '' } else { " ($($api.Detail))" }))
    Write-Host ("Plugin {0}: {1}{2}" -f $plug.Url, $(if ($plug.Ok) { 'up' } else { 'not responding' }), $(if ($plug.Ok) { '' } else { " ($($plug.Detail); expected until the game runs with a save loaded)" }))
    $result.Pending = @($pending)
    if ($WhatIfPreference) {
        Write-Host 'Dry run (-WhatIf): nothing was installed or registered. (Listing NuGet sources can create the default NuGet.Config; that is NuGet behaviour.)'
    }
    if ($pending.Count -gt 0) { $pending | ForEach-Object { Write-Warning "Pending: $_" } }
    else { Write-Host 'Everything requested is in place.' }
    if ($NoRegister -or $NoApiAutostart) { Write-Host 'Next: start the game and load a save, run Iniciar-API.cmd, then ask Claude about your squad.' }
    else { Write-Host 'Next: start the game and load a save, then ask Claude about your squad (the MCP server starts the API by itself; Iniciar-API.cmd is only needed without that).' }
    [PSCustomObject]$result
}

# Dot-sourcing the file (e.g. to test the functions) only loads them. Exit code 1 when items are pending (never for -WhatIf).
if ($MyInvocation.InvocationName -ne '.') {
    if ($Uninstall) {
        $installDir = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($Destination)
        $root = $null
        if ($GameDir) { $root = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($GameDir).TrimEnd('\') }
        else { $found = Find-GameDir; if ($found) { $root = $found.Path } }
        $outcome = Invoke-Uninstall -GameRoot $root -InstallDir $installDir -WhatIf:$WhatIfPreference
    }
    else { $outcome = Invoke-Install }
    if (-not $WhatIfPreference -and @($outcome.Pending).Count -gt 0) {
        # `exit` would drop the object before the host formats it (e.g. under -File), so print the table first.
        $outcome | Out-Host
        exit 1
    }
    $outcome
}
