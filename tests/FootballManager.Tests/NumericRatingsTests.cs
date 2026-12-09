using System.Text.Json;
using System.Text.Json.Nodes;
using FluentResults;
using FootballManager.Api.Mappings;
using FootballManager.Api.Responses.Common;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Effectiveness;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>
/// numericRatings=true: ratings and attributes as numbers (exact), {min, max} (range) and null (masked), against the
/// default text ("12", "11-14", null) that must stay byte for byte what it was.
/// </summary>
public class NumericRatingsTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public NumericRatingsTests(ApiFactory factory)
    {
        MapsterSetup.Ensure();
        _factory = factory;
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new RatingResponseConverter() } };

    private static string Write(RatingResponse rating, bool numeric)
    {
        using var scope = RatingFormat.Use(numeric);
        return JsonSerializer.Serialize(rating, Options);
    }

    [Fact]
    public void By_default_a_rating_is_the_games_text()
    {
        Assert.Equal("\"12\"", Write(new RatingResponse { Min = 12, Max = 12 }, numeric: false));
        Assert.Equal("\"11-14\"", Write(new RatingResponse { Min = 11, Max = 14 }, numeric: false));
    }

    [Fact]
    public void Numerically_an_exact_rating_is_a_number_and_a_range_is_min_and_max()
    {
        Assert.Equal("12", Write(new RatingResponse { Min = 12, Max = 12 }, numeric: true));
        Assert.Equal("{\"min\":11,\"max\":14}", Write(new RatingResponse { Min = 11, Max = 14 }, numeric: true));
    }

    [Fact]
    public void The_format_is_off_again_after_its_scope()
    {
        using (RatingFormat.Use(true))
        {
            Assert.True(RatingFormat.Numeric);
        }

        Assert.False(RatingFormat.Numeric);
    }

    [Theory]
    [InlineData("12", 12, 12)]
    [InlineData("\"12\"", 12, 12)]
    [InlineData("\"11-14\"", 11, 14)]
    [InlineData("{\"min\":11,\"max\":14}", 11, 14)]
    public void A_client_can_read_either_form_back(string json, int min, int max)
    {
        var rating = JsonSerializer.Deserialize<RatingResponse>(json, Options)!;

        Assert.Equal((min, max), (rating.Min, rating.Max));
    }

    [Theory]
    [InlineData("\"abc\"")]
    [InlineData("{\"min\":1}")]
    [InlineData("true")]
    [InlineData("1.5")]
    [InlineData("{\"min\":1.5,\"max\":2}")]
    [InlineData("{\"min\":5,\"max\":2}")]
    [InlineData("\"14-11\"")]
    public void Something_that_is_not_a_rating_is_refused(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RatingResponse>(json, Options));
    }

    [Fact]
    public async Task A_squads_attributes_are_exact_ranges_or_masked_in_both_formats()
    {
        var squad = Substitute.For<ISquadService>();
        squad.GetSquadAsync(default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(new Squad
        {
            TeamName = "Real Vilanova",
            Players =
            [
                new Player
                {
                    Id = 1,
                    Name = "A",
                    Attributes =
                    [
                        new PlayerAttribute { Name = "Finishing", Category = AttributeCategory.Technical, Min = 12, Max = 12 },
                        new PlayerAttribute { Name = "Passing", Category = AttributeCategory.Technical, Min = 11, Max = 14 },
                        new PlayerAttribute { Name = "Consistency", Category = AttributeCategory.Hidden },
                    ],
                },
            ],
        }));
        using var custom = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(squad)));
        using var client = custom.CreateClient();

        var text = await client.GetStringAsync("/api/v1/squad?includeAttributes=true");
        Assert.Contains("\"attributes\":{\"technical\":{\"Finishing\":\"12\",\"Passing\":\"11-14\"},\"hidden\":{\"Consistency\":null}}", text);

        var numeric = await client.GetStringAsync("/api/v1/squad?includeAttributes=true&numericRatings=true");
        Assert.Contains("\"attributes\":{\"technical\":{\"Finishing\":12,\"Passing\":{\"min\":11,\"max\":14}},\"hidden\":{\"Consistency\":null}}", numeric);

        // Anything but true keeps the text; the flag doesn't leak into the next request.
        var other = await client.GetStringAsync("/api/v1/squad?includeAttributes=true&numericRatings=false");
        Assert.Equal(text, other);
        Assert.Equal(text, await client.GetStringAsync("/api/v1/squad?includeAttributes=true"));
    }

    [Fact]
    public async Task A_scouted_players_stars_and_attributes_follow_the_format()
    {
        var scouting = Substitute.For<IScoutingService>();
        scouting.GetPlayersAsync(default, default, default, default, default, default, default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(new ScoutedPlayerList
            {
                Players =
                [
                    new ScoutedPlayer
                    {
                        Id = 7,
                        Name = "B",
                        AbilityStars = new Rating(16, 16),
                        PotentialStars = new Rating(17, 20),
                        Attributes = [new PlayerAttribute { Name = "Pace", Category = AttributeCategory.Physical, Min = 15, Max = 17 }],
                    },
                    new ScoutedPlayer { Id = 8, Name = "C" },
                ],
            }));
        using var custom = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(scouting)));
        using var client = custom.CreateClient();

        var text = JsonNode.Parse(await client.GetStringAsync("/api/v1/scouting/players"))!["players"]!.AsArray();
        Assert.Equal("16", text[0]!["abilityStars"]!.GetValue<string>());
        Assert.Equal("17-20", text[0]!["potentialStars"]!.GetValue<string>());
        Assert.Equal("15-17", text[0]!["attributes"]!["physical"]!["Pace"]!.GetValue<string>());

        var numeric = JsonNode.Parse(await client.GetStringAsync("/api/v1/scouting/players?numericRatings=true"))!["players"]!.AsArray();
        Assert.Equal(16, numeric[0]!["abilityStars"]!.GetValue<int>());
        Assert.Equal(17, numeric[0]!["potentialStars"]!["min"]!.GetValue<int>());
        Assert.Equal(20, numeric[0]!["potentialStars"]!["max"]!.GetValue<int>());
        Assert.Equal(15, numeric[0]!["attributes"]!["physical"]!["Pace"]!["min"]!.GetValue<int>());

        // A player the scouts know nothing about has no stars at all: absent, not null and not zero.
        Assert.Null(numeric[1]!["abilityStars"]);
        Assert.False(numeric[1]!.AsObject().ContainsKey("abilityStars"));
    }

    [Fact]
    public async Task Role_ratings_follow_the_format()
    {
        var tactics = Substitute.For<ITacticsService>();
        tactics.GetRoleFitAsync(default!, default, default, default).ReturnsForAnyArgs(Result.Ok(new RoleFit
        {
            Position = PitchPosition.DC,
            Roles =
            [
                new RoleCandidates
                {
                    Role = "Ball Playing Defender",
                    Players =
                    [
                        new PlayerRoleRating { PlayerId = 1, Name = "D", Rating = new Rating(18, 18) },
                        new PlayerRoleRating { PlayerId = 2, Name = "E", Rating = new Rating(15, 17) },
                    ],
                },
            ],
        }));
        using var custom = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(tactics)));
        using var client = custom.CreateClient();

        var text = await client.GetStringAsync("/api/v1/tactics/role-fit?position=DC");
        Assert.Contains("\"rating\":\"18\"", text);
        Assert.Contains("\"rating\":\"15-17\"", text);

        var numeric = await client.GetStringAsync("/api/v1/tactics/role-fit?position=DC&numericRatings=true");
        Assert.Contains("\"rating\":18", numeric);
        Assert.Contains("\"rating\":{\"min\":15,\"max\":17}", numeric);
    }

    [Fact]
    public async Task Tactics_effectiveness_and_lineup_ratings_follow_the_format_and_a_missing_one_is_absent()
    {
        var tactics = Substitute.For<ITacticsService>();
        tactics.GetTacticsAsync(default, default, default).ReturnsForAnyArgs(Result.Ok(new TeamTactics
        {
            TeamName = "Real Vilanova",
            Slots =
            [
                new TacticSlot
                {
                    Slot = 1,
                    Name = "A",
                    Effectiveness = new TacticalEffectiveness
                    {
                        Overall = new Rating(56, 56),
                        PlayerAbility = new PlayerAbilityScores { Overall = new Rating(40, 55), Capability = null },
                    },
                    Lineup =
                    [
                        new SlotPosition { Index = 0, PlayerId = 1, Effectiveness = new Rating(18, 18) },
                        new SlotPosition { Index = 1, PlayerId = 2, Effectiveness = null },
                    ],
                },
            ],
        }));
        using var custom = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(tactics)));
        using var client = custom.CreateClient();

        var text = JsonNode.Parse(await client.GetStringAsync("/api/v1/tactics"))!["slots"]![0]!;
        Assert.Equal("56", text["effectiveness"]!["overall"]!.GetValue<string>());
        Assert.Equal("40-55", text["effectiveness"]!["playerAbility"]!["overall"]!.GetValue<string>());
        Assert.Equal("18", text["lineup"]![0]!["effectiveness"]!.GetValue<string>());

        var numeric = JsonNode.Parse(await client.GetStringAsync("/api/v1/tactics?numericRatings=true"))!["slots"]![0]!;
        Assert.Equal(56, numeric["effectiveness"]!["overall"]!.GetValue<int>());
        Assert.Equal(40, numeric["effectiveness"]!["playerAbility"]!["overall"]!["min"]!.GetValue<int>());
        Assert.Equal(55, numeric["effectiveness"]!["playerAbility"]!["overall"]!["max"]!.GetValue<int>());
        Assert.Equal(18, numeric["lineup"]![0]!["effectiveness"]!.GetValue<int>());

        foreach (var slot in new[] { text, numeric })
        {
            Assert.False(slot["effectiveness"]!["playerAbility"]!.AsObject().ContainsKey("capability"));
            Assert.False(slot["lineup"]![1]!.AsObject().ContainsKey("effectiveness"));
        }
    }

    [Fact]
    public async Task A_recruitment_focus_minimum_stars_follow_the_format_and_a_missing_one_is_absent()
    {
        var scouting = Substitute.For<IScoutingService>();
        scouting.GetOverviewAsync(default).ReturnsForAnyArgs(Result.Ok(new ScoutingOverview
        {
            Focuses =
            [
                new RecruitmentFocus { Id = 1, Name = "F", MinAbilityStars = new Rating(12, 12), MinPotentialStars = new Rating(14, 16) },
                new RecruitmentFocus { Id = 2, Name = "G" },
            ],
        }));
        using var custom = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(scouting)));
        using var client = custom.CreateClient();

        var text = JsonNode.Parse(await client.GetStringAsync("/api/v1/scouting"))!["focuses"]!;
        Assert.Equal("12", text[0]!["minAbilityStars"]!.GetValue<string>());
        Assert.Equal("14-16", text[0]!["minPotentialStars"]!.GetValue<string>());

        var numeric = JsonNode.Parse(await client.GetStringAsync("/api/v1/scouting?numericRatings=true"))!["focuses"]!;
        Assert.Equal(12, numeric[0]!["minAbilityStars"]!.GetValue<int>());
        Assert.Equal(14, numeric[0]!["minPotentialStars"]!["min"]!.GetValue<int>());
        Assert.Equal(16, numeric[0]!["minPotentialStars"]!["max"]!.GetValue<int>());

        foreach (var focus in new[] { text, numeric })
        {
            Assert.False(focus[1]!.AsObject().ContainsKey("minAbilityStars"));
        }
    }

    [Fact]
    public async Task Parallel_requests_each_get_their_own_format()
    {
        var squad = Substitute.For<ISquadService>();
        squad.GetSquadAsync(default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Ok(new Squad
        {
            TeamName = "Real Vilanova",
            Players = [new Player { Id = 1, Name = "A", Attributes = [new PlayerAttribute { Name = "Passing", Category = AttributeCategory.Technical, Min = 11, Max = 14 }] }],
        }));
        using var custom = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(squad)));
        using var client = custom.CreateClient();

        var results = await Task.WhenAll(Enumerable.Range(0, 40).Select(async i =>
        {
            var numeric = i % 2 == 0;
            var body = await client.GetStringAsync("/api/v1/squad?includeAttributes=true" + (numeric ? "&numericRatings=true" : ""));
            return (numeric, body);
        }));

        Assert.All(results, r => Assert.Equal(r.numeric, r.body.Contains("{\"min\":11,\"max\":14}")));
        Assert.All(results, r => Assert.Equal(!r.numeric, r.body.Contains("\"11-14\"")));
    }

    [Fact]
    public void Swagger_describes_a_rating_as_text_number_or_range_and_documents_the_parameter()
    {
        using var scope = _factory.Services.CreateScope();
        var document = scope.ServiceProvider.GetRequiredService<Swashbuckle.AspNetCore.Swagger.ISwaggerProvider>().GetSwagger("v1");

        var rating = document.Components.Schemas["ScoutedPlayerResponse"].Properties["abilityStars"];
        Assert.Equal(["string", "integer", "object"], rating.OneOf.Select(o => o.Type));
        Assert.All(document.Paths.Values.SelectMany(p => p.Operations.Values),
            operation => Assert.Contains(operation.Parameters, parameter => parameter.Name == "numericRatings"));
    }
}
