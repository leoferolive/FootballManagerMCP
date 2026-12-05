using FootballManager.Api.Extensions;
using Microsoft.Extensions.Configuration;

namespace FootballManager.Tests;

public class SeqLoggingTests
{
    private static IConfiguration Config(string? serverUrl) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(serverUrl is null ? [] : [new("Seq:ServerUrl", serverUrl)])
            .Build();

    // WriteToSeqIfConfigured adds the sink exactly when this returns a URL, so this is what decides whether Seq is on.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Without_a_server_URL_Seq_isnt_configured(string? serverUrl)
    {
        Assert.Null(SeqLogging.GetServerUrl(Config(serverUrl)));
    }

    [Fact]
    public void A_configured_server_URL_is_returned_trimmed()
    {
        Assert.Equal("http://localhost:5342", SeqLogging.GetServerUrl(Config(" http://localhost:5342 ")));
    }
}
