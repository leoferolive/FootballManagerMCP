using System.Net;
using FootballManager.Infrastructure;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Settings;
using FootballManager.Plugin;
using Microsoft.Extensions.DependencyInjection;

namespace FootballManager.Tests;

public class BridgeAccessTests
{
    private const string Token = "0123456789abcdef0123456789abcdef";
    private static readonly IPAddress Remote = IPAddress.Parse("100.69.133.69");

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    public void With_no_token_loopback_peers_are_let_in(string address) =>
        Assert.Equal(BridgeAccess.Decision.Allowed, BridgeAccess.Decide("", null, IPAddress.Parse(address)));

    [Theory]
    [InlineData("192.168.0.5")]
    [InlineData("100.120.3.5")]
    [InlineData("::ffff:10.0.0.1")]
    public void With_no_token_other_peers_are_refused(string address) =>
        Assert.Equal(BridgeAccess.Decision.NotLoopback, BridgeAccess.Decide(null, null, IPAddress.Parse(address)));

    [Fact]
    public void With_no_token_an_unknown_peer_is_refused() =>
        Assert.Equal(BridgeAccess.Decision.NotLoopback, BridgeAccess.Decide("", null, null));

    [Fact]
    public void With_no_token_a_header_changes_nothing() =>
        Assert.Equal(BridgeAccess.Decision.NotLoopback, BridgeAccess.Decide("", Token, Remote));

    [Fact]
    public void With_a_token_the_right_header_is_let_in_from_anywhere()
    {
        Assert.Equal(BridgeAccess.Decision.Allowed, BridgeAccess.Decide(Token, Token, Remote));
        Assert.Equal(BridgeAccess.Decision.Allowed, BridgeAccess.Decide(Token, Token, IPAddress.Loopback));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0123456789abcdef0123456789abcdeX")]
    [InlineData("0123456789abcdef0123456789abcdef0")]
    [InlineData("0123456789abcdef")]
    [InlineData("0123456789abcdef0123456789abcdef,0123456789abcdef0123456789abcdef")]
    public void With_a_token_a_missing_or_wrong_header_is_unauthorized_even_from_loopback(string? presented) =>
        Assert.Equal(BridgeAccess.Decision.Unauthorized, BridgeAccess.Decide(Token, presented, IPAddress.Loopback));

    [Fact]
    public void A_token_shorter_than_the_minimum_is_not_used_and_falls_back_to_loopback_only()
    {
        const string Short = "short-secret";

        Assert.True(BridgeAccess.IsTooShort(Short));
        Assert.False(BridgeAccess.IsUsableToken(Short));
        Assert.Equal(BridgeAccess.Decision.Allowed, BridgeAccess.Decide(Short, null, IPAddress.Loopback));
        Assert.Equal(BridgeAccess.Decision.NotLoopback, BridgeAccess.Decide(Short, Short, Remote));
    }

    [Fact]
    public void The_minimum_length_is_24()
    {
        Assert.True(BridgeAccess.IsUsableToken(new string('a', 24)));
        Assert.False(BridgeAccess.IsUsableToken(new string('a', 23)));
        Assert.False(BridgeAccess.IsTooShort(""));
    }

    private static HttpClient BridgeClient(string? token)
    {
        var services = new ServiceCollection();
        services.AddInfrastructureServices(new InfrastructureSettings { GameBridgeBaseUrl = "http://localhost:5121", GameBridgeToken = token });
        return services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>().CreateClient(GameBridge.HttpClientName);
    }

    [Fact]
    public void The_api_sends_the_token_to_the_bridge_when_configured()
    {
        var client = BridgeClient(Token);

        Assert.Equal(Token, Assert.Single(client.DefaultRequestHeaders.GetValues("X-MCPFM-Token")));
    }

    [Fact]
    public void The_api_trims_the_token_it_sends()
    {
        var client = BridgeClient(Token + "\n");

        Assert.Equal(Token, Assert.Single(client.DefaultRequestHeaders.GetValues("X-MCPFM-Token")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void The_api_sends_no_token_header_when_none_is_configured(string? token) =>
        Assert.False(BridgeClient(token).DefaultRequestHeaders.Contains("X-MCPFM-Token"));

    [Fact]
    public void Each_target_sends_its_own_trimmed_token_or_the_shared_one()
    {
        var services = new ServiceCollection();
        services.AddInfrastructureServices(new InfrastructureSettings
        {
            GameBridgeBaseUrl = "http://localhost:5121",
            GameBridgeToken = Token + "\r\n",
            Targets =
            [
                new BridgeTargetSettings { Name = "pc", BaseUrl = "http://pc:5121", Token = "pc-" + Token + "\n" },
                new BridgeTargetSettings { Name = "deck", BaseUrl = "http://deck:5121" }
            ]
        });
        var factory = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();

        Assert.Equal("pc-" + Token, Assert.Single(factory.CreateClient("GameBridge:pc").DefaultRequestHeaders.GetValues("X-MCPFM-Token")));
        Assert.Equal(Token, Assert.Single(factory.CreateClient("GameBridge:deck").DefaultRequestHeaders.GetValues("X-MCPFM-Token")));
    }
}
