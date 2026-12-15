FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# The build context is the repository root: Directory.Build.props carries the version.
COPY Directory.Build.props ./
COPY src/FootballManager/ src/FootballManager/
RUN dotnet publish src/FootballManager/FootballManager.Api/FootballManager.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# The career notes (MCPFM_NOTES_GIT) run the git CLI, and a push over SSH (deploy key) needs the ssh client.
# Mounts: the notes clone at MCPFM_NOTES_PATH (a volume, owned by the user the container runs as) and, for a deploy key,
# a read-only Secret with the key and known_hosts referenced by MCPFM_NOTES_GIT_SSH_COMMAND (see deploy/k8s/notes-example.yaml).
RUN apt-get update \
    && apt-get install -y --no-install-recommends git openssh-client \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish /app
WORKDIR /app
EXPOSE 8080
ENTRYPOINT ["dotnet", "FootballManager.Api.dll"]
