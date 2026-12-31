using System.Net;
using FootballManager.Plugin.Http;

namespace FootballManager.Tests;

/// <summary>Where the plugin's bridge listens and which Host it answers (#255).</summary>
public class BridgeAddressesTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void It_listens_on_loopback_only_unless_a_token_protects_it_under_wine(bool hasToken, bool isWine)
    {
        Assert.Equal(
            [new IPEndPoint(IPAddress.Loopback, 5121), new IPEndPoint(IPAddress.IPv6Loopback, 5121)],
            BridgeAddresses.ToListen(5121, hasToken, isWine));
    }

    [Fact]
    public void Under_wine_with_a_token_it_listens_on_every_ipv4_address()
    {
        Assert.Equal(
            [new IPEndPoint(IPAddress.Any, 5121), new IPEndPoint(IPAddress.IPv6Loopback, 5121)],
            BridgeAddresses.ToListen(5121, hasUsableToken: true, isWine: true));
    }

    [Theory]
    [InlineData("localhost:5121")]
    [InlineData("LOCALHOST:5121")]
    [InlineData("localhost")]
    [InlineData("127.0.0.1:5121")]
    [InlineData("[::1]:5121")]
    public void Names_no_web_page_can_own_are_answered(string host)
    {
        Assert.True(BridgeAddresses.IsAllowedHost(host, 5121));
    }

    [Theory]
    [InlineData("")]
    [InlineData("evil.example:5121")]
    [InlineData("localhost.evil.example:5121")]
    [InlineData("localhost:5122")]
    [InlineData("localhost:5121:5121")]
    [InlineData("192.168.0.10:5121")]
    [InlineData("evil@localhost:5121")]
    public void Any_other_host_is_refused(string host)
    {
        Assert.False(BridgeAddresses.IsAllowedHost(host, 5121));
    }

    [Fact]
    public void Outside_windows_there_is_no_wine_to_find()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.False(BridgeAddresses.IsWine());
        }
    }
}
