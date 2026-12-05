using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace FootballManager.Tests;

/// <summary>
/// The API reads its appsettings.json from the executable's folder, not from the working directory, so a published
/// API started from anywhere (MCP auto-start, logon task, shortcut) still finds its configuration (#69).
/// </summary>
public class ApiContentRootTests
{
    [Fact]
    public void Content_root_is_the_folder_of_the_executable_not_the_working_directory()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var root = factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;

        Assert.Equal(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), Path.TrimEndingDirectorySeparator(root));
    }
}
