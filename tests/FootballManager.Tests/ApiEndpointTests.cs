using McpServer;

namespace FootballManager.Tests;

public class ApiEndpointTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Without_the_setting_the_default_address_is_used(string? configured)
    {
        Assert.Equal(new Uri("http://localhost:5120"), ApiEndpoint.Resolve(configured));
    }

    [Theory]
    [InlineData("http://localhost:6000", "http://localhost:6000/")]
    [InlineData("  http://127.0.0.1:5200  ", "http://127.0.0.1:5200/")]
    [InlineData("https://fm.example:8443/", "https://fm.example:8443/")]
    public void A_valid_http_URL_is_used_as_given(string configured, string expected)
    {
        Assert.Equal(new Uri(expected), ApiEndpoint.Resolve(configured));
    }

    [Theory]
    [InlineData("localhost:5120")]
    [InlineData("not a url")]
    [InlineData("/relative")]
    [InlineData("ftp://localhost:5120")]
    [InlineData("http://localhost:5120/base")]
    [InlineData("http://localhost:5120?x=1")]
    [InlineData("http://user:pw@localhost:5120")]
    public void An_invalid_URL_fails_naming_the_setting(string configured)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => ApiEndpoint.Resolve(configured));

        Assert.Contains("MCPFM_API_URL", exception.Message);
    }
}
