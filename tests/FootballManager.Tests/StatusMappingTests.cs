using FootballManager.Api.Responses.Status;
using FootballManager.Domain.Status;
using Mapster;

namespace FootballManager.Tests;

public class StatusMappingTests
{
    private readonly TypeAdapterConfig _config = new();

    public StatusMappingTests()
    {
        new Api.Mappings.MappingConfig().Register(_config);
    }

    [Fact]
    public void The_response_carries_the_status_and_the_apis_own_version()
    {
        var status = new GameStatus
        {
            Plugin = new PluginStatus { Reachable = true, Name = "MCPFM Bridge", Version = "0.13.1" },
            Save = new SaveStatus { Loaded = true, Name = "Real Vilanova - FM27" },
            Career = new CareerStatus { Date = new DateOnly(2028, 7, 11), Team = "Real Vilanova" },
            Flow = new FlowStatus { ContinueState = "CanContinue", LiveMatch = false, MatchPeriod = "FirstHalf", MatchTime = "25:27" },
            Writes = new WriteStatus { Allowed = true },
            Compatibility = new CompatibilityStatus { GameVersionKnown = true, ReadsTested = true, Note = "ok" },
            Warnings = ["careful"]
        };

        var response = status.Adapt<GameStatusResponse>(_config);

        Assert.False(string.IsNullOrWhiteSpace(response.Api.Version));
        Assert.DoesNotContain('+', response.Api.Version);
        Assert.Equal(VersionTests.ExpectedVersion(), response.Api.Version);
        Assert.Equal("0.13.1", response.Plugin.Version);
        Assert.Equal(new DateOnly(2028, 7, 11), response.Career!.Date);
        Assert.False(response.Flow!.LiveMatch);
        Assert.Equal("FirstHalf", response.Flow.MatchPeriod);
        Assert.Equal("25:27", response.Flow.MatchTime);
        Assert.True(response.Writes.Allowed);
        Assert.False(response.Compatibility!.WritesTested);
        Assert.Equal(["careful"], response.Warnings);
    }

    [Fact]
    public void What_couldnt_be_read_stays_null()
    {
        var response = new GameStatus().Adapt<GameStatusResponse>(_config);

        Assert.Null(response.Plugin.Reachable);
        Assert.Null(response.Game);
        Assert.Null(response.Save);
        Assert.Null(response.Career);
        Assert.Null(response.Compatibility);
    }
}
