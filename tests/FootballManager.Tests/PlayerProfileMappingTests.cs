using FootballManager.Domain.Common;
using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Transfers;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Tests;

// get_player's maps: the bio on top of a scouted player, and the answer's shape (the same names as get_scouted_players).
public class PlayerProfileMappingTests
{
    private readonly TypeAdapterConfig _config = new();

    public PlayerProfileMappingTests()
    {
        new MappingConfig().Register(_config);
        new Api.Mappings.MappingConfig().Register(_config);
    }

    [Fact]
    public void A_scouted_record_reads_into_the_profile_with_the_scouted_players_rules()
    {
        var profile = new BridgeScoutedPlayerDto
        {
            Id = 7,
            Name = "Rui",
            AbilityStars = new FootballManager.Infrastructure.Dtos.Tactics.BridgeRatingDto { MinValue = 14, MaxValue = 16 },
            Knowledge = new BridgeKnowledgeDto { ActualValue = 3, MaxValue = 5 },
            IsShortlisted = true
        }.Adapt<PlayerProfile>(_config);

        Assert.Equal((14, 16), (profile.AbilityStars!.Min, profile.AbilityStars.Max));
        Assert.Equal((3, 5), (profile.KnowledgeLevel, profile.KnowledgeMax));
        Assert.True(profile.IsShortlisted);
    }

    [Fact]
    public void The_bio_sets_what_the_game_shows_for_any_player_and_a_count_of_minus_one_is_none()
    {
        var profile = new PlayerProfile { Id = 7, Name = "Rui" };

        MappingConfig.AddBio(profile, new BridgePlayerBioDto
        {
            DateOfBirth = "1900-01-01",
            Height = 0,
            ClubId = -1,
            InternationalCaps = -1,
            CareerAppearances = 0,
            LoanIsValid = false,
            CurrentInjury = new BridgeInjuryDto { IsActive = false, InjuryDescription = "old" },
            TrialIsValid = false
        });

        Assert.Null(profile.DateOfBirth);
        Assert.Null(profile.HeightCm);
        Assert.Null(profile.ClubId);
        Assert.Null(profile.InternationalCaps);
        Assert.Equal(0, profile.CareerAppearances);
        Assert.Null(profile.Loan);
        Assert.Null(profile.Injury);
        Assert.Null(profile.TrialUntil);
        Assert.Null(profile.Contract);
        Assert.Null(profile.SeasonStats);
    }

    [Fact]
    public void The_response_keeps_the_scouted_names_and_leaves_out_what_is_false_or_empty()
    {
        var profile = new PlayerProfile
        {
            Id = 7,
            Name = "Rui",
            AbilityStars = new Rating(14, 16),
            KnowledgeLevel = 3,
            KnowledgeMax = 5,
            PositionCodes = [PitchPosition.DC, PitchPosition.DM],
            IsOwnClub = false,
            IsInjured = false,
            Contract = new PlayerContract { EndDate = "2029-06-30", FullWage = new MoneyValue { Amount = 5000m, Display = "5.000 € p/s" } },
            Bonuses = [new ContractAddOn { Name = "Bónus" }]
        };

        var response = profile.Adapt<Api.Responses.Players.PlayerProfileResponse>(_config);

        Assert.Equal((14, 16, "3/5"), (response.AbilityStars!.Min, response.AbilityStars.Max, response.KnowledgeLevel));
        Assert.Equal(["DC", "DM"], response.PositionCodes);
        Assert.Null(response.IsOwnClub);
        Assert.Null(response.IsInjured);
        Assert.Null(response.Traits);
        Assert.Null(response.Warnings);
        Assert.Equal((5000m, "5.000 € p/s"), (response.Contract!.FullWage!.Amount, response.Contract.FullWage.Display));
        Assert.Equal("Bónus", Assert.Single(response.Bonuses!).Name);
    }
}
