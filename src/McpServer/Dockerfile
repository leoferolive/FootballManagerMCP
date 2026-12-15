# MCP server in HTTP mode (MCPFM_TRANSPORT=http), for a remote host (e.g. Kubernetes behind `tailscale serve`).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# The build context is the repository root: Directory.Build.props carries the version.
COPY Directory.Build.props ./
COPY src/McpServer/ src/McpServer/
RUN dotnet publish src/McpServer/McpServer.csproj -c Release -o /app/publish -p:DebugType=none

FROM mcr.microsoft.com/dotnet/aspnet:10.0
COPY --from=build /app/publish /app
WORKDIR /app
# HTTP only; the bearer token (MCPFM_HTTP_TOKEN, 32+ characters) has no default: without it the server refuses to start.
# Inside a container the server must listen on all interfaces; publish or expose the port only to a trusted network.
ENV MCPFM_TRANSPORT=http \
    MCPFM_HTTP_URLS=http://0.0.0.0:5130 \
    MCPFM_API_URL=http://mcpfm-api:8080
EXPOSE 5130
USER $APP_UID
ENTRYPOINT ["dotnet", "McpServer.dll"]
