using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using FootballManager.Infrastructure.Clients;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// get_player's client: the profile is read in records at the place the player was found at, with fog of war as the game applies
// it (the answers below are composed from the shapes of the game's own, see the README for what still needs a live check).
public class PlayerProfileBridgeClientTests
{
    private const int Outsider = 2000100700;
    private const int OwnPlayer = 1900286;
    private const string OutsiderPath = "Club.MainTeam.Division.TeamList[10].Players[UniqueId=2000100700]";
    private const string OwnPath = "Club.MainTeam.Players[UniqueId=1900286]";

    private readonly RouteHandler _game;
    private readonly PlayerProfileBridgeClient _client;
    private readonly Places _places = new();
    private string _bioPending = string.Empty;

    static PlayerProfileBridgeClientTests()
    {
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    public PlayerProfileBridgeClientTests()
    {
        _game = new RouteHandler(Answer);

        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(_game) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        _client = new PlayerProfileBridgeClient(bridge, new GameVocabulary(bridge), _places);

        _places.Known = new Dictionary<int, PlayerPlace>
        {
            [Outsider] = new("Human", OutsiderPath),
            [OwnPlayer] = new("Human", OwnPath)
        };
    }

    private IEnumerable<string> Reads => _game.Paths.Select(Uri.UnescapeDataString).Where(path => path.StartsWith("/get", StringComparison.Ordinal));

    // The record at a place: the scouted paths, the bio's, or (own squad) the contract's private side; told apart by a path only it asks.
    private string Answer(string rawPath)
    {
        var path = Uri.UnescapeDataString(rawPath);

        if (path.Contains("/enums", StringComparison.Ordinal))
        {
            // The game's enums for the tactic keys and the status flags, as captured (Fixtures/Tactics).
            return path.Contains("PlayerStatusFlag", StringComparison.Ordinal) ? "{}" : File.ReadAllText(
                Path.Combine(Path.GetDirectoryName(SourcePath())!, "Fixtures", "Tactics", "enums.json"), System.Text.Encoding.UTF8);
        }

        var id = path.Contains("UniqueId=1900286", StringComparison.Ordinal) ? OwnPlayer : Outsider;

        if (path.Contains("FullContract.ContractBonuses", StringComparison.Ordinal))
        {
            return """
                {"values":{"UniqueId":__ID__,"FullContract.AgreedPlayingTime":{"DisplayValue":"Jogador Importante","SortValue":23},
                "FullContract.ContractBonuses":{"List":[{"AddOnNameString":"Bónus por Presença","AddOnValueString":"1.000 €","IsDisabled":false}]},
                "FullContract.ContractClauses":{"List":[{"AddOnNameString":"Cláusula de Rescisão","AddOnValueString":"5M €"}]},
                "ContractRenewalDecisionStaffAdviceString":"Propor Contrato"}}
                """.Replace("__ID__", id.ToString());
        }

        if (path.Contains("TotalCareerGoals", StringComparison.Ordinal))
        {
            return """
                {"values":{"UniqueId":__ID__,"Name":"Rui Costa","Age":24,"PositionCombined":4680,"Personality":"Equilibrado","IsInjured":true,"AverageRating":7.1234,
                "DateOfBirth":"2004-03-02","Height":183,"NationalitiesText":"Portugal, Brasil","HomeGrownNationsText":"Portugal","NaturalPositionShortString":"MC",
                "PlayerTraits":[{"Text":"Tenta jogadas de primeira","Hint":"hint"},{"Text":""}],"Club.UniqueId":74010202,"Club.Name":"Maringá",
                "PlayerNationalTeamAppearances":3,"PlayerNationalTeamGoals":-1,"TotalCareerAppearances":120,"TotalCareerGoals":15,
                "TotalCareerLeagueAppearances":100,"TotalCareerLeagueGoals":12,"ActiveInterestedClubsCount":2,"ActiveTransferOffersCount":1,
                "LoanStatusDetails":{"TransferStatusCategory":0,"TransferStatusDescription":{"Text":"Listado para empréstimo"}},
                "LoanContract.IsValid":true,"LoanContract.EndDate":"2029-06-30","ContractClub.Name":"Real Vilanova",
                "CurrentInjury":{"IsActive":true,"InjuryDescription":"Uma virilha apertada","InjuryReturnDays":9,"InjuryDurationLong":"Regressa em 9 dias"},
                "CurrentInjuryIsRecurring":false,
                "FullContract.EndDate":"2029-06-30","FullContract.HasEndDate":true,
                "FullContract.ContractStatusWithType":{"DisplayValue":"Contrato a tempo inteiro","SortValue":3},
                "ContextContractWeeklyWage":{"DisplayValue":"N/D","PropertyValue":0},
                "FullContract.Wage":{"DisplayValue":"5.000 € p/s","SortValue":5000},
                "TransferValueRange":{"TransferValueRangeString":"1M € - 2M €","AskingPrice":-1},
                "Appearances":20,"Minutes":1500,"Goals":3,"Assists":4,"ExpectedGoals":2.5}__PENDING__}
                """.Replace("__ID__", id.ToString()).Replace("__PENDING__", _bioPending);
        }

        // The scouted record.
        return """
            {"values":{"UniqueId":__ID__,"Name":"Rui Costa","Age":24,"Positions":"M (C)","Club.Name":"Maringá","Nation.Name":"Portugal",
            "ShortScoutRecommendation":"Excelente","ScoutRecommendationGrade":9,"ScoutRecommendation":"Seria uma excelente contratação.",
            "ScoutCurrentAbilityStarRange":{"MinValue":14,"MaxValue":16},
            "ScoutingKnowledgeLevel":{"ActualValue":3,"MaxValue":5,"Text":"Razoável"},"IsShortlisted":true}}
            """.Replace("__ID__", id.ToString());
    }

    [Fact]
    public async Task A_warning_of_the_place_search_reaches_the_profile_once()
    {
        _places.Reported.Add("Recruitment focus 12 no longer exists in the game: left out of the places searched for the player.");

        var profile = await _client.GetPlayerAsync(Outsider, [], includeAbility: false, includeStats: false, includeReport: false);

        Assert.Single(profile!.Warnings, warning => warning.Contains("focus 12", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_profile_joins_what_the_scouts_know_with_his_bio_and_contract()
    {
        var profile = await _client.GetPlayerAsync(Outsider, [], includeAbility: false, includeStats: true, includeReport: false);

        Assert.NotNull(profile);
        Assert.Equal(("Rui Costa", 24, "Maringá"), (profile.Name, profile.Age, profile.Club));
        Assert.Equal("Excelente", profile.GradeLabel);
        Assert.Equal((3, 5), (profile.KnowledgeLevel, profile.KnowledgeMax));
        Assert.True(profile.IsShortlisted);
        Assert.False(profile.IsOwnClub);

        Assert.Equal(("2004-03-02", 183, 74010202), (profile.DateOfBirth, profile.HeightCm, profile.ClubId));
        Assert.Equal("Portugal, Brasil", profile.Nationalities);
        Assert.Equal([PitchPosition.DL, PitchPosition.WBL, PitchPosition.ML, PitchPosition.AML], profile.PositionCodes);
        Assert.Equal("Tenta jogadas de primeira", Assert.Single(profile.Traits).Name);
        Assert.Equal((3, null, 120, 15), (profile.InternationalCaps, profile.InternationalGoals, profile.CareerAppearances, profile.CareerGoals));
        Assert.True(profile.IsInjured);
        Assert.Equal(7.12, profile.AverageRating);
        Assert.Equal((9, "Regressa em 9 dias"), (profile.Injury!.ReturnDays, profile.Injury.Return));
        Assert.Equal("Listado para empréstimo", profile.LoanStatus);
        Assert.Equal(("Real Vilanova", "Maringá", "2029-06-30"), (profile.Loan!.FromClub, profile.Loan.ToClub, profile.Loan.EndDate));
        Assert.Equal((2, 1), (profile.InterestedClubsCount, profile.ActiveTransferOffersCount));

        Assert.Equal("2029-06-30", profile.Contract!.EndDate);
        Assert.Null(profile.Contract.Wage);
        Assert.Equal((5000m, "5.000 € p/s"), (profile.Contract.FullWage!.Amount, profile.Contract.FullWage.Display));
        Assert.Null(profile.Contract.AskingPrice);
        Assert.Equal((20, 1500, 3), (profile.SeasonStats!.Appearances, profile.SeasonStats.Minutes, profile.SeasonStats.Goals));

        // The private side of a contract isn't read for another club's player.
        Assert.Null(profile.SquadStatus);
        Assert.DoesNotContain(Reads, path => path.Contains("FullContract.ContractBonuses", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_injury_and_traits_the_game_left_pending_are_said_unknown()
    {
        _bioPending = ",\"pending\":[\"IsInjured\",\"PlayerTraits\"]";

        var profile = await _client.GetPlayerAsync(Outsider, [], false, false, false);

        Assert.Contains(profile!.Warnings, warning => warning.Contains("injury", StringComparison.Ordinal) && warning.Contains("unknown", StringComparison.Ordinal));
        Assert.Contains(profile.Warnings, warning => warning.Contains("traits", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_player_of_the_own_squad_comes_with_the_contracts_private_side()
    {
        var profile = await _client.GetPlayerAsync(OwnPlayer, [], false, false, false);

        Assert.True(profile!.IsOwnClub);
        Assert.Null(profile.KnowledgeLevel);
        Assert.Null(profile.Knowledge);
        Assert.Equal("Jogador Importante", profile.SquadStatus);
        Assert.Equal("Propor Contrato", profile.RenewalAdvice);
        Assert.Equal("Bónus por Presença", Assert.Single(profile.Bonuses!).Name);
        Assert.Equal("Cláusula de Rescisão", Assert.Single(profile.Clauses!).Name);
    }

    [Fact]
    public async Task Only_what_is_asked_for_is_read()
    {
        await _client.GetPlayerAsync(Outsider, [new AttributeDefinition("Finishing", AttributeCategory.Technical)], false, includeStats: false, includeReport: false);

        var asked = string.Join(' ', Reads);
        Assert.Contains("AttributeFinishing.AttributeMinValue", asked);
        Assert.DoesNotContain("AttributeAmbition", asked);
        Assert.DoesNotContain("PlayerCurrentAbility", asked);
        Assert.DoesNotContain("ShotsPer90", asked);
        Assert.DoesNotContain("PlayerReportForContextTeam", asked);
        Assert.All(Reads, path => Assert.Contains("contexts=true", path, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Hidden_values_and_the_report_are_read_on_request()
    {
        await _client.GetPlayerAsync(Outsider, [new AttributeDefinition("Ambition", AttributeCategory.Hidden)], includeAbility: true, false, includeReport: true);

        var asked = string.Join(' ', Reads);
        Assert.Contains("AttributeAmbition.AttributeMinValue", asked);
        Assert.Contains("PlayerCurrentAbility", asked);
        Assert.Contains("PlayerReportForContextTeam", asked);
    }

    [Fact]
    public async Task A_player_no_place_holds_is_null_without_any_read()
    {
        Assert.Null(await _client.GetPlayerAsync(42, [], false, true, true));
        Assert.Empty(Reads);
    }

    [Fact]
    public async Task A_place_that_now_holds_another_player_is_not_taken_for_him()
    {
        _places.Known[Outsider] = new PlayerPlace("Human", "Club.MainTeam.Division.TeamList[10].Players[UniqueId=1900286]");

        Assert.Null(await _client.GetPlayerAsync(Outsider, [], false, false, false));
    }

    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    private sealed class Places : IPlayerPlaces
    {
        public Dictionary<int, PlayerPlace> Known { get; set; } = [];

        // What a source reports it couldn't read (a stale recruitment focus), handed to the caller as the real one does.
        public List<string> Reported { get; } = [];

        public Task<Dictionary<int, PlayerPlace>> PlacesOfAsync(
            IReadOnlyCollection<int> playerIds, List<string> warnings, CancellationToken cancellationToken = default)
        {
            warnings.AddRange(Reported);
            return PlacesOfAsync(playerIds, cancellationToken);
        }

        public Task<Dictionary<int, PlayerPlace>> PlacesOfAsync(IReadOnlyCollection<int> playerIds, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(playerIds.Where(Known.ContainsKey).ToDictionary(id => id, id => Known[id]));
        }
    }
}
