#Requires -Version 5.1
<#
.SYNOPSIS
  One-command setup for MCPFM: checks the prerequisites, builds and installs the game plugin, publishes the MCP
  server and API, and registers the MCP server with Claude Code and Claude Desktop.

.DESCRIPTION
  Steps (each one is reported; a step that cannot run is skipped with the reason and what to do):
    1. Prerequisites: .NET 10 SDK, and at least one enabled NuGet source (without one the plugin build fails with
       NU1100; the script offers to add https://api.nuget.org/v3/index.json as 'nuget.org').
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

  Supports -WhatIf: detection and diagnosis still run (they only read); nothing is built, copied, added or registered.
  Returns an object with what was found and done.

.PARAMETER GameDir
  The Football Manager 27 folder (the one with fm.exe). Default: detected.

.PARAMETER Destination
  Where the MCP server and API are published (passed to publish.ps1). Default: %LOCALAPPDATA%\MCPFM.

.PARAMETER ApiUrl
  Value for MCPFM_API_URL, only needed when the API is not on http://localhost:5120.

.PARAMETER NoRegister
  Do not register the MCP server in Claude Code / Claude Desktop.

.PARAMETER SkipPlugin
  Do not build or install the plugin (only the MCP server and API).

.PARAMETER SkipServer
  Do not publish the MCP server and API (only the plugin).

.PARAMETER Force
  Do not ask before adding the nuget.org source.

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
function Get-NuGetSource {
    $lines = @(& dotnet nuget list source --format Short)
    return @($lines | Where-Object { $_ -match '^[ED]\s+\S' } | ForEach-Object {
        [PSCustomObject]@{ Enabled = ($_ -match '^E'); Url = ($_ -replace '^[ED]\s+', '').Trim() }
    })
}

function Confirm-NuGetSource {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param([switch]$Force)

    $sources = @(Get-NuGetSource)
    $enabled = @($sources | Where-Object Enabled)
    if ($enabled.Count -gt 0) { Write-Host "NuGet: $($enabled.Count) enabled source(s) ($($enabled[0].Url))"; return $true }

    $why = if ($sources.Count -gt 0) { 'all NuGet sources are disabled' } else { 'no NuGet source is configured' }
    $manual = "dotnet nuget add source $script:NuGetUrl -n nuget.org"
    Write-Warning "NuGet: $why, so the build fails with NU1100."
    if (-not $PSCmdlet.ShouldProcess('NuGet user config', "Add source nuget.org ($script:NuGetUrl)")) { return $false }
    if (-not $Force) {
        $ok = $false
        try { $ok = $PSCmdlet.ShouldContinue("Add the official NuGet source ($script:NuGetUrl)?", 'NuGet') } catch { $ok = $false }
        if (-not $ok) { throw "Add the NuGet source and run again (or pass -Force):`n  $manual" }
    }
    if ($sources.Count -gt 0) { & dotnet nuget enable source nuget.org | Out-Host }
    else { & dotnet nuget add source $script:NuGetUrl -n nuget.org | Out-Host }
    if ($LASTEXITCODE -ne 0) { throw "Could not configure the NuGet source (exit code $LASTEXITCODE). Run: $manual" }
    return $true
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
    return $candidates | Where-Object { Test-Path -LiteralPath (Join-Path $_.Path 'fm.exe') } | Sort-Object Path -Descending | Select-Object -First 1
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

# ---------------------------------------------------------------- file operations

function Test-Administrator {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Runs Copy/Remove on the game folder as the current user; only when that is denied, repeats just that operation in
# an elevated PowerShell (UAC prompt). Paths travel inside an -EncodedCommand, never as extra arguments.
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
            Copy-Item -LiteralPath $p -Destination $d -Force -ErrorAction Stop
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
    $body = "`$ErrorActionPreference='Stop'; `$op='$Operation'; `$p=$(& $q $Path); `$d=$(& $q $Destination); & {$do} `$op `$p `$d"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($body))
    $proc = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -Verb RunAs -Wait -PassThru -WindowStyle Hidden `
        -ArgumentList @('-NoProfile', '-NonInteractive', '-EncodedCommand', $encoded)
    if ($proc.ExitCode -ne 0) { throw "The elevated $Operation failed (exit code $($proc.ExitCode))." }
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

function Invoke-Uninstall {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param([string]$GameRoot, [Parameter(Mandatory)][string]$InstallDir)

    # publish.ps1 has a param block: dot-sourcing it here sets $Destination/$Register/$ApiUrl in THIS function's
    # scope, which is why this function uses other names. It brings Get-ClaudeDesktopConfigPaths.
    . (Join-Path $PSScriptRoot 'publish.ps1')

    Write-Step 'Plugin'
    if ($GameRoot) {
        $plugin = Join-Path $GameRoot 'BepInEx\plugins\MCPFM'
        if (Test-Path -LiteralPath $plugin) {
            if ((Get-GameProcess -GameDir $GameRoot).Count -gt 0) { throw 'The game is running with the plugin loaded: close Football Manager and run again.' }
            if ($PSCmdlet.ShouldProcess($plugin, 'Remove the plugin folder')) {
                Invoke-GameFileOperation -Operation Remove -Path $plugin
                Write-Host "Removed $plugin"
            }
        }
        else { Write-Host "Plugin not installed ($plugin)." }
    }
    else { Write-Host 'Game folder not found; plugin skipped.' }

    Write-Step 'Claude registrations'
    if (Get-Command claude -ErrorAction SilentlyContinue) {
        if ($PSCmdlet.ShouldProcess('Claude Code (user scope)', "Remove '$script:ServerName'")) {
            $eap = $ErrorActionPreference
            $ErrorActionPreference = 'Continue'   # 'remove' of a missing name writes to stderr
            try { & claude mcp remove $script:ServerName --scope user 2>&1 | Out-Host }
            finally { $ErrorActionPreference = $eap }
        }
    }
    else { Write-Warning "The 'claude' CLI was not found; skipping Claude Code." }
    foreach ($config in @(Get-ClaudeDesktopConfigPaths)) {
        Write-Host "Claude Desktop: $config"
        Remove-ClaudeDesktopEntry -Path $config -ServerName $script:ServerName -WhatIf:$WhatIfPreference
    }

    Write-Step 'Published files'
    foreach ($sub in @(@('McpServer', 'McpServer'), @('Api', 'FootballManager.Api'))) {
        $dir = Join-Path $InstallDir $sub[0]
        if (-not (Test-Path -LiteralPath $dir)) { Write-Host "Not published ($dir)."; continue }
        $running = @(Get-Process -Name $sub[1] -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -and $_.Path.StartsWith($dir + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($running.Count -gt 0) { throw "$($sub[1]).exe is running from $dir (PID $($running.Id -join ', ')). Stop it and run again." }
        if ($PSCmdlet.ShouldProcess($dir, 'Remove')) { Remove-Item -LiteralPath $dir -Recurse -Force; Write-Host "Removed $dir" }
    }
    if ((Test-Path -LiteralPath $InstallDir) -and -not (Get-ChildItem -LiteralPath $InstallDir -Force) -and $PSCmdlet.ShouldProcess($InstallDir, 'Remove the empty folder')) {
        Remove-Item -LiteralPath $InstallDir -Force
    }
    Write-Host ''
    Write-Host 'Done. BepInEx, the .NET SDK and the NuGet source were left in place. Fully quit Claude Desktop (tray icon) and reopen it.'
}

# ---------------------------------------------------------------- main

function Invoke-Install {
    $dest = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($Destination)
    $pending = New-Object System.Collections.Generic.List[string]
    $result = [ordered]@{
        GameDir = $null; GameSource = $null; BepInExVersion = $null; BepInExReady = $false
        PluginInstalled = $false; ServerPublished = $false; Registered = $false; Pending = @()
    }

    Write-Step 'Prerequisites'
    $sdks = @(Get-DotnetSdk)
    if (-not ($sdks | Where-Object { $_ -match '^10\.' })) {
        throw ".NET 10 SDK not found (installed: $(if ($sdks) { $sdks -join ', ' } else { 'none' })). Install it: https://dotnet.microsoft.com/download/dotnet/10.0"
    }
    Write-Host ".NET SDK: $(($sdks | Where-Object { $_ -match '^10\.' } | Select-Object -Last 1))"
    Confirm-NuGetSource -Force:$Force -WhatIf:$WhatIfPreference | Out-Null

    $needGame = -not $SkipPlugin
    $game = $null
    if ($needGame) {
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
            else { $result.PluginInstalled = [bool](Install-Plugin -GameDir $game.Path -WhatIf:$WhatIfPreference) }
        }
    }

    if (-not $SkipServer) {
        Write-Step 'MCP server and API (publish.ps1)'
        $publishArgs = @{ Destination = $dest; Register = (-not $NoRegister); WhatIf = $WhatIfPreference }
        if ($ApiUrl) { $publishArgs['ApiUrl'] = $ApiUrl }
        $published = & (Join-Path $PSScriptRoot 'publish.ps1') @publishArgs
        if ($published) {
            $result.ServerPublished = -not $WhatIfPreference
            $result.Registered = (-not $NoRegister) -and (-not $WhatIfPreference)
            $result['Publish'] = $published
        }
    }

    Write-Step 'Summary'
    $result.Pending = @($pending)
    if ($WhatIfPreference) { Write-Host 'Dry run (-WhatIf): nothing was changed.' }
    if ($pending.Count -gt 0) { $pending | ForEach-Object { Write-Warning "Pending: $_" } }
    else { Write-Host 'Everything requested is in place.' }
    Write-Host 'Next: start the game and load a save (plugin on http://localhost:5121/status), run Iniciar-API.cmd, then ask Claude about your squad.'
    [PSCustomObject]$result
}

# Dot-sourcing the file (e.g. to test the functions) only loads them.
if ($MyInvocation.InvocationName -ne '.') {
    if ($Uninstall) {
        $installDir = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($Destination)
        $root = $null
        if ($GameDir) { $root = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($GameDir).TrimEnd('\') }
        else { $found = Find-GameDir; if ($found) { $root = $found.Path } }
        Invoke-Uninstall -GameRoot $root -InstallDir $installDir -WhatIf:$WhatIfPreference
    }
    else { Invoke-Install }
}
