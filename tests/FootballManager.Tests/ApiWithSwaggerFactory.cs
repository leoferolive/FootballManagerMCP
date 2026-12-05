using Microsoft.AspNetCore.Hosting;

namespace FootballManager.Tests;

/// <summary>The in-memory API started with Swagger:Enabled=true.</summary>
public sealed class ApiWithSwaggerFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Swagger:Enabled", "true");
    }
}
