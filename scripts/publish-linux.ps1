#Requires -Version 5.1
<#
.SYNOPSIS
  Publishes the MCPFM MCP server and API as self-contained linux-x64 builds (no .NET needed to run them).

.DESCRIPTION
  For hosts that run the core without Docker. Output: <Destination>\McpServer\McpServer (single file, compressed) and
  <Destination>\Api\FootballManager.Api (a folder: Serilog's sinks can't be found in a single-file app).
  Run the MCP server with MCPFM_TRANSPORT=http and MCPFM_HTTP_TOKEN set (see README, "Uso remoto (HTTP)").
  Does not touch the Windows install of publish.ps1 and registers nothing. Supports -WhatIf. For containers, the
  Dockerfiles do their own publish.

.PARAMETER Destination
  Output folder. Default: .\publish-linux under the repository.

.EXAMPLE
  .\scripts\publish-linux.ps1 -Destination C:\temp\mcpfm-linux
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$Destination = (Join-Path (Split-Path -Parent $PSScriptRoot) 'publish-linux')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Publish-Linux {
    param([string]$Project, [string[]]$ExtraArgs, [string]$Output)
    $dotnetArgs = @('publish', (Join-Path $root $Project), '--configuration', 'Release', '--runtime', 'linux-x64',
        '--self-contained', 'true', '-p:DebugType=none') + $ExtraArgs + @('--output', $Output)
    & dotnet @dotnetArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $Project (exit code $LASTEXITCODE)." }
}

$mcp = Join-Path $Destination 'McpServer'
$api = Join-Path $Destination 'Api'
if ($PSCmdlet.ShouldProcess($mcp, 'Publish the MCP server (linux-x64)')) {
    Publish-Linux -Project 'src/McpServer/McpServer.csproj' -Output $mcp -ExtraArgs @(
        '-p:PublishSingleFile=true', '-p:EnableCompressionInSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true')
}
if ($PSCmdlet.ShouldProcess($api, 'Publish the API (linux-x64)')) {
    Publish-Linux -Project 'src/FootballManager/FootballManager.Api/FootballManager.Api.csproj' -Output $api -ExtraArgs @()
}
[pscustomobject]@{ McpServer = Join-Path $mcp 'McpServer'; Api = Join-Path $api 'FootballManager.Api' }
