using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;

namespace FootballManager.Tests;

/// <summary>
/// The real API started in memory, as it starts by default (Swagger off). The game's plugin and Seq are pointed at
/// addresses nothing listens on, so a test can never reach the game running on this machine, or its logs server.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("InfrastructureSettings:GameBridgeBaseUrl", "http://127.0.0.1:1");
        builder.UseSetting("Seq:ServerUrl", "http://127.0.0.1:1");
    }
}
