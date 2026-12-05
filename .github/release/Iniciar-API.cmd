@echo off
rem Starts the MCPFM API on the port the MCP server expects (5120), on this machine only.
rem A published API ignores launchSettings.json, so without this it would listen on port 5000.
rem If you change the port, also set MCPFM_API_URL (e.g. http://localhost:5200) for the MCP server.
rem Extra arguments are passed through, e.g. Iniciar-API.cmd --InfrastructureSettings:GameBridgeBaseUrl=http://localhost:5121
cd /d "%~dp0"
if "%ASPNETCORE_URLS%"=="" set ASPNETCORE_URLS=http://localhost:5120
"%~dp0FootballManager.Api.exe" %*
