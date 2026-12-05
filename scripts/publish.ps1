#Requires -Version 5.1
<#
.SYNOPSIS
  Publishes the MCPFM MCP server and API as self-contained win-x64 executables, and optionally registers the
  MCP server with Claude Code and Claude Desktop.

.DESCRIPTION
  Uses the same publish flags as the CI release (.github/workflows/ci.yml), so the output matches the release zips:
    <Destination>\McpServer\McpServer.exe    single file; the MCP client starts it (stdio).
    <Destination>\Api\FootballManager.Api.exe + Iniciar-API.cmd    start the API with Iniciar-API.cmd (port 5120).
  No .NET runtime is needed to RUN the result; the .NET SDK is needed to publish.

  Each folder is replaced on every run (published to a temp folder first, so a failed publish keeps the old
  install). Put local API settings in environment variables, not in the published appsettings.json.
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

.EXAMPLE
  .\scripts\publish.ps1 -WhatIf

.EXAMPLE
  .\scripts\publish.ps1 -Register -ApiUrl http://localhost:5200
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'MCPFM'),
    [switch]$Register,
    [string]$ApiUrl
)

$ErrorActionPreference = 'Stop'
$ServerName = 'football-manager'

function Get-RepoRoot { Split-Path -Parent $PSScriptRoot }

function Invoke-DotnetPublish {
    param([string]$Project, [string[]]$ExtraArgs, [string]$Output)
    $dotnetArgs = @('publish', $Project, '--configuration', 'Release', '--runtime', 'win-x64',
        '--self-contained', 'true', '-p:DebugType=none') + $ExtraArgs + @('--output', $Output)
    # Out-Host keeps dotnet's output out of the function's return value.
    & dotnet @dotnetArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $Project (exit code $LASTEXITCODE)." }
}

# Publishes to a temp folder, then swaps it into place, so a failed publish does not destroy a working install.
function Publish-Component {
    param([string]$Name, [string]$Project, [string[]]$ExtraArgs, [string]$Target, [string]$ExeName)
    $exe = Join-Path $Target $ExeName
    if (-not $PSCmdlet.ShouldProcess($Target, "Publish $Name")) { return $exe }

    $running = Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($ExeName)) -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($Target, [StringComparison]::OrdinalIgnoreCase) }
    if ($running) { throw "$ExeName is running from $Target (PID $($running.Id -join ', ')). Stop it and run again." }

    $staging = Join-Path ([IO.Path]::GetTempPath()) ("mcpfm-publish-" + [guid]::NewGuid().ToString('N'))
    try {
        Write-Host "Publishing $Name..."
        Invoke-DotnetPublish -Project $Project -ExtraArgs $ExtraArgs -Output $staging
        if (Test-Path -LiteralPath $Target) { Remove-Item -LiteralPath $Target -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $Target | Out-Null
        Copy-Item -Path (Join-Path $staging '*') -Destination $Target -Recurse -Force
    }
    finally {
        if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    }
    return $exe
}

# Merges mcpServers.football-manager into a Claude Desktop config, keeping every other key. Creates a timestamped
# backup of an existing file first and refuses to touch a file that is not valid JSON.
function Merge-ClaudeDesktopConfig {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][string]$ExePath, [string]$ApiUrl)

    $config = $null
    if (Test-Path -LiteralPath $Path) {
        $raw = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
        if ($raw -and $raw.Trim()) {
            try { $config = $raw | ConvertFrom-Json }
            catch { throw "$Path is not valid JSON; fix it or remove it and run again. ($($_.Exception.Message))" }
        }
    }
    if ($null -eq $config) { $config = New-Object PSCustomObject }
    if ($config -isnot [PSCustomObject]) { throw "$Path does not contain a JSON object at the top level." }

    if (-not $config.PSObject.Properties['mcpServers'] -or $config.mcpServers -isnot [PSCustomObject]) {
        $config | Add-Member -NotePropertyName mcpServers -NotePropertyValue (New-Object PSCustomObject) -Force
    }

    # Keep any env the user already set on the entry; MCPFM_API_URL is only touched when -ApiUrl is given.
    $envBlock = New-Object PSCustomObject
    $existing = $config.mcpServers.PSObject.Properties[$ServerName]
    if ($existing -and $existing.Value.PSObject.Properties['env'] -and $existing.Value.env -is [PSCustomObject]) {
        $envBlock = $existing.Value.env
    }
    if ($ApiUrl) { $envBlock | Add-Member -NotePropertyName MCPFM_API_URL -NotePropertyValue $ApiUrl -Force }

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
    param([string]$ExePath, [string]$ApiUrl)
    if (-not (Get-Command claude -ErrorAction SilentlyContinue)) {
        Write-Warning "The 'claude' CLI was not found; skipping Claude Code. Install it, or run:`n  claude mcp add --scope user $ServerName -- `"$ExePath`""
        return
    }
    if (-not $PSCmdlet.ShouldProcess("Claude Code (user scope)", "Register '$ServerName' -> $ExePath")) { return }
    # 'add' fails when the name exists, so remove first; a failure here only means it was not registered.
    & claude mcp remove $ServerName --scope user *> $null
    $addArgs = @('mcp', 'add', '--scope', 'user', $ServerName)
    if ($ApiUrl) { $addArgs += @('-e', "MCPFM_API_URL=$ApiUrl") }
    $addArgs += @('--', $ExePath)
    & claude @addArgs
    if ($LASTEXITCODE -ne 0) { throw "claude mcp add failed (exit code $LASTEXITCODE)." }
}

function Invoke-Publish {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'The .NET SDK (dotnet) was not found in PATH.' }
    $root = Get-RepoRoot
    $Destination = [IO.Path]::GetFullPath($Destination)

    $mcpExe = Publish-Component -Name 'MCP server' -Project (Join-Path $root 'src\McpServer\McpServer.csproj') `
        -ExtraArgs @('-p:PublishSingleFile=true', '-p:EnableCompressionInSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true') `
        -Target (Join-Path $Destination 'McpServer') -ExeName 'McpServer.exe'

    $apiDir = Join-Path $Destination 'Api'
    $apiExe = Publish-Component -Name 'API' -Project (Join-Path $root 'src\FootballManager\FootballManager.Api\FootballManager.Api.csproj') `
        -ExtraArgs @() -Target $apiDir -ExeName 'FootballManager.Api.exe'

    # The start script (port 5120, the one the MCP server expects) is the same one the release zip ships.
    $startScript = Join-Path $apiDir 'Iniciar-API.cmd'
    if ($PSCmdlet.ShouldProcess($startScript, 'Write the API start script')) {
        Copy-Item -LiteralPath (Join-Path $root '.github\release\Iniciar-API.cmd') -Destination $startScript -Force
    }

    if ($Register) {
        Register-ClaudeCode -ExePath $mcpExe -ApiUrl $ApiUrl
        $configs = @(Get-ClaudeDesktopConfigPaths)
        if ($configs.Count -eq 0) { Write-Host 'Claude Desktop config folder not found; skipping Claude Desktop.' }
        foreach ($config in $configs) {
            Write-Host "Claude Desktop: $config"
            Merge-ClaudeDesktopConfig -Path $config -ExePath $mcpExe -ApiUrl $ApiUrl -WhatIf:$WhatIfPreference
        }
        if ($configs.Count -gt 0) { Write-Host 'Fully quit Claude Desktop (tray icon) and reopen it to load the server.' }
    }

    Write-Host ''
    Write-Host "MCP server: $mcpExe"
    Write-Host "API:        $startScript   (leave it running; http://localhost:5120/health)"
    if (-not $Register) { Write-Host "Register it with: claude mcp add --scope user $ServerName -- `"$mcpExe`"  (or re-run with -Register)" }

    [PSCustomObject]@{ McpServerExe = $mcpExe; ApiExe = $apiExe; ApiStartScript = $startScript; Destination = $Destination }
}

# Dot-sourcing the file (e.g. to test Merge-ClaudeDesktopConfig) only loads the functions.
if ($MyInvocation.InvocationName -ne '.') { Invoke-Publish }
