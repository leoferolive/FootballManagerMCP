FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# The build context is the repository root: Directory.Build.props carries the version.
COPY Directory.Build.props ./
COPY src/FootballManager/ src/FootballManager/
RUN dotnet publish src/FootballManager/FootballManager.Api/FootballManager.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
COPY --from=build /app/publish /app
WORKDIR /app
EXPOSE 8080
ENTRYPOINT ["dotnet", "FootballManager.Api.dll"]
