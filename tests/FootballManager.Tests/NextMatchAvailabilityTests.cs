using System.Text.Json;
using System.Text.Json.Serialization;
using FootballManager.Api.Mappings;
using FootballManager.Api.Responses.Players;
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
    [InlineData("InjuredNotInTraining", "Injured")]
    [InlineData("HasDoesNotTrainInjury", "Injured")]
    [InlineData("CupTied", "Ineligible")]
    [InlineData("NoWorkPermit", "Ineligible")]
    [InlineData("UnregisteredWithRestrictedRule", "NotRegistered")]
    [InlineData("RegisteredForDifferentTeam", "NotRegistered")]
    [InlineData("International", "InternationalDuty")]
    [InlineData("OnLoanTo", "OnLoan")]
    public void A_blocking_status_makes_him_unavailable_with_a_stable_key(string gameKey, string reason)
    {
        var result = NextMatchAvailability.Of(PlayerWith(gameKey));

        Assert.False(result.Available);
        Assert.Equal(reason, Assert.Single(result.Reasons!).Key);
    }

    [Theory]
    [InlineData("Suspended", 1, "Suspended")]
    [InlineData("Ineligible", 24, "Ineligible")]
    [InlineData("Ineligible", 10, "NotRegistered")]
    public void A_non_zero_ineligibility_reason_blocks_him(string key, int ineligibility, string reason)
    {
        // As read live on 27.2.0: a flagless team row, "Suspenso" / "Suspenso para o proximo jogo".
        var player = new Player
        {
            Id = 1,
            Name = "X",
            Statuses = [new PlayerStatus { Key = key, Label = "Suspenso", Detail = "Suspenso para o proximo jogo", IneligibilityReason = ineligibility }]
        };

        var result = NextMatchAvailability.Of(player);

        Assert.False(result.Available);
        var only = Assert.Single(result.Reasons!);
        Assert.Equal(reason, only.Key);
        Assert.Contains("Suspenso para o proximo jogo", only.Detail);
        Assert.Null(result.Note);
    }

    [Fact]
    public void A_player_in_rehab_marked_injured_is_out_with_the_games_detail()
    {
        // Seen live: InjuredInLightTraining + IsInjured + a fitness test "not recommended".
        var player = PlayerWith("InjuredInLightTraining", "FitnessTestResult");
        player.Statuses[0].Detail = "Rehab, back in 7 days";
        player.IsInjured = true;

        var result = NextMatchAvailability.Of(player);

        Assert.False(result.Available);
        var injured = Assert.Single(result.Reasons!);
        Assert.Equal("Injured", injured.Key);
        Assert.Equal("Rehab, back in 7 days", injured.Detail);
        Assert.Equal(["FitnessTest"], result.Warnings!.Select(w => w.Key));
    }

    [Fact]
    public void Light_training_without_the_injured_field_only_warns()
    {
        var result = NextMatchAvailability.Of(PlayerWith("InjuredInLightTraining"));

        Assert.True(result.Available);
        Assert.Equal("InjuredInLightTraining", Assert.Single(result.Warnings!).Key);
    }

    [Fact]
    public void Real_harmless_and_registration_keys_do_not_make_him_unknown()
    {
        var result = NextMatchAvailability.Of(PlayerWith("TransferListed", "OnLoanFrom", "SeniorInternational", "IsU21", "IsO35",
            "U21DoesntNeedRegistered", "HomegrownPlayerFromClub1521", "MlsReserve", "PlayerWaitingOnPromiseForHappiness", "SlightConcern"));

        Assert.True(result.Available);
        Assert.Null(result.Warnings);
        Assert.Null(result.Note);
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
        var player = PlayerWith("FitnessTestResult", "NeedsARest", "OnAYellowCard", "TransferListed", "Wanted");
        player.MatchSharpness = 40;

        var result = NextMatchAvailability.Of(player);

        Assert.True(result.Available);
        Assert.Equal(["FitnessTest", "NeedsRest", "OnAYellowCard", "LowMatchSharpness"], result.Warnings!.Select(w => w.Key));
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
        var result = NextMatchAvailability.Of(PlayerWith("SomethingNew", "CupTied"));

        Assert.False(result.Available);
        Assert.Null(result.Note);
    }

    [Fact]
    public void Unknown_availability_is_written_as_an_explicit_null_even_when_nulls_are_ignored()
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

        var json = JsonSerializer.Serialize(NextMatchAvailability.Of(PlayerWith("SomethingNew")), options);

        Assert.Contains("\"available\":null", json);
        Assert.DoesNotContain("\"reasons\"", json);
    }

    [Fact]
    public void A_player_whose_statuses_were_not_read_has_no_next_match()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
        var unread = PlayerWith();
        unread.StatusesUnread = true;

        Assert.Null(Mapster.TypeAdapter.Adapt<PlayerResponse>(unread).NextMatch);
        Assert.True(Mapster.TypeAdapter.Adapt<PlayerResponse>(PlayerWith()).NextMatch!.Available);
    }
}
