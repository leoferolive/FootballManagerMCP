using FootballManager.Api.Mappings;
using FootballManager.Domain.Players;

namespace FootballManager.Tests;

public class NextMatchAvailabilityTests
{
    private static Player PlayerWith(params string?[] keys)
    {
        return new Player
        {
            Id = 1,
            Name = "X",
            Statuses = keys.Select(k => new PlayerStatus { Key = k, Label = k }).ToList()
        };
    }

    [Fact]
    public void No_status_and_good_fitness_is_available()
    {
        var result = NextMatchAvailability.Of(PlayerWith());

        Assert.True(result.Available);
        Assert.Null(result.Reasons);
        Assert.Null(result.Warnings);
    }

    [Theory]
    [InlineData("Injured", "Injured")]
    [InlineData("Banned", "Suspended")]
    [InlineData("Unregistered", "NotRegistered")]
    [InlineData("Ineligible", "Ineligible")]
    [InlineData("InternationalDuty", "InternationalDuty")]
    public void A_blocking_status_makes_him_unavailable_with_a_stable_key(string gameKey, string reason)
    {
        var result = NextMatchAvailability.Of(PlayerWith(gameKey));

        Assert.False(result.Available);
        Assert.Equal(reason, Assert.Single(result.Reasons!).Key);
    }

    [Fact]
    public void The_injured_field_counts_without_a_status_and_is_not_doubled()
    {
        var player = PlayerWith("Injured");
        player.IsInjured = true;

        Assert.Single(NextMatchAvailability.Of(player).Reasons!);
        Assert.False(NextMatchAvailability.Of(new Player { Id = 2, Name = "Y", IsInjured = true }).Available);
    }

    [Fact]
    public void A_player_on_loan_out_is_unavailable()
    {
        var result = NextMatchAvailability.Of(new Player { Id = 3, Name = "Z", LoanClub = "Other FC" });

        Assert.False(result.Available);
        Assert.Equal("OnLoan", result.Reasons![0].Key);
        Assert.Equal("Other FC", result.Reasons[0].Detail);
    }

    [Fact]
    public void Warnings_do_not_block()
    {
        var player = PlayerWith("FitnessTest", "NeedsRest", "TransferListed", "Wanted");
        player.MatchSharpness = 40;

        var result = NextMatchAvailability.Of(player);

        Assert.True(result.Available);
        Assert.Equal(["FitnessTest", "NeedsRest", "LowMatchSharpness"], result.Warnings!.Select(w => w.Key));
    }

    [Fact]
    public void An_unknown_status_leaves_availability_unknown()
    {
        var result = NextMatchAvailability.Of(PlayerWith("SomethingNew", null));

        Assert.Null(result.Available);
        Assert.Contains("SomethingNew", result.Note);
    }

    [Fact]
    public void A_blocking_reason_wins_over_unknown_statuses()
    {
        var result = NextMatchAvailability.Of(PlayerWith("SomethingNew", "Banned"));

        Assert.False(result.Available);
        Assert.Null(result.Note);
    }

    [Fact]
    public void Interest_is_not_a_rest_warning()
    {
        Assert.Null(NextMatchAvailability.Of(PlayerWith("Interest")).Warnings);
    }
}
