using FootballManager.Api.PlanTokens;
using Microsoft.Extensions.Options;

namespace FootballManager.Tests;

/// <summary>A clock the test moves.</summary>
public sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new(2026, 10, 6, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

public class PlanTokenServiceTests
{
    private static readonly PlanState Today = new("2026-10-06");

    private readonly FakeTimeProvider _clock = new();

    private PlanTokenService Create(int ttlMinutes = 10) =>
        new(Options.Create(new PlanTokenOptions { TtlMinutes = ttlMinutes }), _clock);

    [Fact]
    public void A_token_redeems_once_for_the_same_tool_request_and_state()
    {
        var service = Create();
        var issued = service.Issue("set_tactic", "abc", Today, 3);

        var first = service.Redeem(issued.Token, "set_tactic", "abc", Today);
        Assert.True(first.Accepted);
        Assert.Equal(3, first.Count);

        Assert.Equal(PlanTokenStatus.AlreadyUsed, service.Redeem(issued.Token, "set_tactic", "abc", Today).Status);
    }

    [Fact]
    public void A_token_expires_after_the_time_to_live()
    {
        var service = Create(ttlMinutes: 10);
        var issued = service.Issue("set_tactic", "abc", Today, null);
        Assert.Equal(_clock.GetUtcNow().AddMinutes(10), issued.ExpiresAt);

        _clock.Advance(TimeSpan.FromMinutes(9));
        Assert.True(service.Redeem(issued.Token, "set_tactic", "abc", Today).Accepted);

        var late = service.Issue("set_tactic", "abc", Today, null);
        _clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(PlanTokenStatus.Expired, service.Redeem(late.Token, "set_tactic", "abc", Today).Status);
    }

    [Fact]
    public void A_change_of_request_or_state_refuses_without_using_up_the_token()
    {
        var service = Create();
        var issued = service.Issue("set_tactic", "abc", new PlanState("2026-10-06", "h1", "the tactic"), null);

        Assert.Equal(PlanTokenStatus.RequestChanged, service.Redeem(issued.Token, "set_tactic", "xyz", new PlanState("2026-10-06", "h1")).Status);

        var date = service.Redeem(issued.Token, "set_tactic", "abc", new PlanState("2026-10-07", "h1"));
        Assert.Equal(PlanTokenStatus.StateChanged, date.Status);
        Assert.Contains("date changed", date.Message);

        var detail = service.Redeem(issued.Token, "set_tactic", "abc", new PlanState("2026-10-06", "h2", "the tactic"));
        Assert.Equal(PlanTokenStatus.StateChanged, detail.Status);
        Assert.Contains("The tactic changed", detail.Message);

        // Nothing above used it up: the plan as shown still applies.
        Assert.True(service.Redeem(issued.Token, "set_tactic", "abc", new PlanState("2026-10-06", "h1")).Accepted);
    }

    [Fact]
    public void A_token_made_in_one_career_is_refused_in_another_on_the_same_date()
    {
        var service = Create();
        var issued = service.Issue("create_recruitment_focus", "abc", new PlanState("2026-10-06", Career: "investigation"), null);

        var other = service.Redeem(issued.Token, "create_recruitment_focus", "abc", new PlanState("2026-10-06", Career: "career"));
        Assert.Equal(PlanTokenStatus.StateChanged, other.Status);
        Assert.Contains("Another save", other.Message);

        // Not used up: back in the save it was made in, the plan still applies.
        Assert.True(service.Redeem(issued.Token, "create_recruitment_focus", "abc", new PlanState("2026-10-06", Career: "investigation")).Accepted);
    }

    [Fact]
    public void A_token_belongs_to_its_tool()
    {
        var service = Create();
        var issued = service.Issue("offer_trials", "abc", Today, null);

        Assert.Equal(PlanTokenStatus.WrongTool, service.Redeem(issued.Token, "end_trials", "abc", Today).Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("a.b")]
    [InlineData("a.b.c")]
    public void Garbage_is_malformed(string token)
    {
        Assert.Equal(PlanTokenStatus.Malformed, Create().Redeem(token, "set_tactic", "abc", Today).Status);
    }

    [Fact]
    public void An_edited_token_is_refused_by_its_signature()
    {
        var service = Create();
        var issued = service.Issue("set_tactic", "abc", Today, 1);
        var parts = issued.Token.Split('.');

        // A payload from another token of the same API (valid JSON) under this token's signature.
        var other = service.Issue("set_tactic", "abc", Today, 99).Token.Split('.');

        Assert.Equal(PlanTokenStatus.Malformed, service.Redeem($"{other[0]}.{parts[1]}", "set_tactic", "abc", Today).Status);
    }

    [Fact]
    public void A_restarted_api_does_not_accept_the_old_tokens()
    {
        var issued = Create().Issue("set_tactic", "abc", Today, null);

        // Each service has its own key, made at start.
        var restarted = Create();
        var verdict = restarted.Redeem(issued.Token, "set_tactic", "abc", Today);

        Assert.Equal(PlanTokenStatus.Malformed, verdict.Status);
        Assert.Contains("restarted", verdict.Message);
    }

    [Fact]
    public void The_time_to_live_is_at_least_a_minute()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), Create(ttlMinutes: 0).Ttl);
    }
}

public class PlanRequestTests
{
    private sealed record Body(int Slot, string? Style, Dictionary<string, string>? Instructions, List<int>? Bench, int? ExpectedPlayers = null);

    [Fact]
    public void Key_order_nulls_and_expectedPlayers_do_not_matter()
    {
        var shown = new Body(2, "Gegenpress", new() { ["Tempo"] = "High", ["Line"] = "Low" }, [1, 2]);
        var applied = new Body(2, "Gegenpress", new() { ["Line"] = "Low", ["Tempo"] = "High" }, [1, 2], ExpectedPlayers: 5);

        Assert.Equal(PlanRequest.Hash(shown), PlanRequest.Hash(applied));
        Assert.Equal(PlanRequest.Hash(new Body(2, null, null, null)), PlanRequest.Hash(new { slot = 2 }));
    }

    [Fact]
    public void A_different_value_order_of_a_list_or_route_changes_the_hash()
    {
        var bench = PlanRequest.Hash(new Body(2, null, null, [1, 2]));

        Assert.NotEqual(bench, PlanRequest.Hash(new Body(2, null, null, [2, 1])));
        Assert.NotEqual(bench, PlanRequest.Hash(new Body(3, null, null, [1, 2])));
        Assert.NotEqual(PlanRequest.Hash(null, ("playerId", 5)), PlanRequest.Hash(null, ("playerId", 6)));
    }
}
