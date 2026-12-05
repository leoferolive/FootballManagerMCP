using System.Net;
using System.Text;
using FootballManager.Application.Exceptions;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos.Tactics;
using FootballManager.Infrastructure.Mappings;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// What the game calls the numbers a tactic holds, read from the plugin's /enums: aliases, prefixes and the values that
// aren't roles, as the game's own enums carry them.
public class GameVocabularyTests
{
    private const string TacticEnums =
        "{\"FM.UI.TacticalStyles\":{\"Balanced\":0,\"Gegenpress\":3,\"AliasOfGegenpress\":3}," +
        "\"FM.UI.TacticMentalities\":{\"Cautious\":1,\"Positive\":4}," +
        "\"FM.UI.Formation\":{\"Formation442\":10,\"Formation4231\":11,\"Odd\":12}," +
        "\"FM.UI.InPossessionRole\":{\"NoRole\":0,\"Playmaker\":4,\"PlaymakerDuty\":8,\"Poacher\":9223372036854775808}," +
        "\"FM.UI.OutOfPossessionRole\":{\"OPNoRole\":0,\"OPStopper\":2,\"OPStopperDuty\":16,\"OPTrackingCentreForward\":32}}";

    private const string StatusEnums = "{\"FM.UI.PlayerStatusFlag\":{\"Injured\":1,\"Banned\":2,\"AliasOfInjured\":1}}";

    private readonly List<string> _paths = [];

    private GameVocabulary Vocabulary(Func<string, (HttpStatusCode, string)> answer)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(new Plugin(path =>
        {
            _paths.Add(path);
            return answer(path);
        }))
        { BaseAddress = new Uri("http://localhost:5121") });

        return new GameVocabulary(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));
    }

    private static (HttpStatusCode, string) Ok(string body) => (HttpStatusCode.OK, body);

    [Fact]
    public async Task The_tactic_keys_are_read_once_and_named_as_the_edits_take_them()
    {
        var vocabulary = Vocabulary(_ => Ok(TacticEnums));

        var keys = await vocabulary.KeysAsync(default);
        var again = await vocabulary.KeysAsync(default);

        Assert.Same(keys, again);
        Assert.Single(_paths);
        Assert.StartsWith("/enums?types=", _paths[0]);
        Assert.Contains("FM.UI.TacticalStyles", Uri.UnescapeDataString(_paths[0]));
        Assert.Equal("Gegenpress", keys.Styles[3]);
        Assert.Equal("Positive", keys.Mentalities[4]);
        Assert.Equal("442", keys.Formations[10]);
        Assert.Equal("Odd", keys.Formations[12]);
        Assert.Equal(10, TacticKeys.IdOf(keys.Formations, "442"));
        Assert.Null(TacticKeys.IdOf(keys.Formations, "nope"));
    }

    [Fact]
    public async Task Roles_leave_out_no_role_and_the_duty_flags_and_drop_the_out_of_possession_prefix()
    {
        var keys = await Vocabulary(_ => Ok(TacticEnums)).KeysAsync(default);

        Assert.Equal(["Playmaker", "Poacher"], keys.Roles(inPossession: true).Values.Order());
        Assert.Equal(["Stopper", "TrackingCentreForward"], keys.Roles(inPossession: false).Values.Order());
        Assert.Equal("Poacher", keys.InPossessionRoles[9223372036854775808UL]);
    }

    [Fact]
    public async Task An_answer_missing_one_of_the_enums_is_an_error_not_a_silent_gap()
    {
        var vocabulary = Vocabulary(_ => Ok("{\"FM.UI.TacticalStyles\":{\"Balanced\":0}}"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => vocabulary.KeysAsync(default));

        Assert.Contains("The game sent no", error.Message);
    }

    [Fact]
    public async Task The_status_flag_names_keep_the_first_name_of_a_shared_value_and_are_read_once()
    {
        var vocabulary = Vocabulary(_ => Ok(StatusEnums));

        var keys = await vocabulary.StatusKeysAsync(default);
        await vocabulary.StatusKeysAsync(default);

        Assert.Equal("Injured", keys[1]);
        Assert.Equal("Banned", keys[2]);
        Assert.Equal(2, keys.Count);
        Assert.Single(_paths);
    }

    [Fact]
    public async Task Status_flags_the_game_does_not_send_are_none()
    {
        Assert.Empty(await Vocabulary(_ => Ok("{}")).StatusKeysAsync(default));
    }

    [Fact]
    public async Task The_instruction_catalogs_are_read_from_their_own_endpoints_once_each()
    {
        var vocabulary = Vocabulary(path => path switch
        {
            "/instructions" => Ok("[{\"instruction\":\"Tempo\",\"teamInstructionId\":5,\"name\":\"Ritmo\",\"phase\":\"InPossession\",\"options\":[]}]"),
            "/player-instructions" => Ok("[]"),
            _ => (HttpStatusCode.NotFound, "no such path")
        });

        var team = await vocabulary.TeamInstructionsAsync(default);
        await vocabulary.TeamInstructionsAsync(default);
        var player = await vocabulary.PlayerInstructionsAsync(default);

        Assert.Equal(("Tempo", "Ritmo"), (team.Single().Instruction, team.Single().Name));
        Assert.Empty(player);
        Assert.Equal(["/instructions", "/player-instructions"], _paths);
    }

    [Fact]
    public async Task A_catalog_the_game_has_not_built_yet_is_reported_as_the_game_not_answering()
    {
        var vocabulary = Vocabulary(_ => (HttpStatusCode.ServiceUnavailable, "Open the tactics screen first.\nmore"));

        var error = await Assert.ThrowsAsync<GameUnavailableException>(() => vocabulary.TeamInstructionsAsync(default));

        Assert.Contains("503", error.Message);
        Assert.Contains("Open the tactics screen first.", error.Message);
        Assert.DoesNotContain("more", error.Message);
    }

    // ---- styles the game recommends

    [Fact]
    public void Recommended_styles_are_listed_by_key_with_their_labels_and_unknown_ones_left_out()
    {
        var settings = new BridgeTacticOverviewDto
        {
            RecommendedStyles = [3, 0, 99],
            StyleOptions =
            [
                new FootballManager.Infrastructure.Dtos.BridgeOptionDto { PropertyValue = 3, DisplayValue = "Pressao alta" },
                new FootballManager.Infrastructure.Dtos.BridgeOptionDto { PropertyValue = 3, DisplayValue = "Duplicada" },
                new FootballManager.Infrastructure.Dtos.BridgeOptionDto
                {
                    RowData = new FootballManager.Infrastructure.Dtos.BridgeOptionDto { PropertyValue = 0, DisplayValue = "Equilibrado" }
                }
            ]
        };
        var keys = new Dictionary<long, string> { [0] = "Balanced", [3] = "Gegenpress" };

        var styles = TacticsBridgeClient.RecommendedStyles(settings, keys);

        Assert.Equal([("Gegenpress", "Pressao alta"), ("Balanced", "Equilibrado")], styles.Select(s => (s.Key, s.Label)));
    }

    [Fact]
    public void Without_recommendations_or_options_there_are_no_recommended_styles()
    {
        Assert.Empty(TacticsBridgeClient.RecommendedStyles(new BridgeTacticOverviewDto(), new Dictionary<long, string>()));
    }

    [Theory]
    [InlineData("PI_SHOOT_MORE", "ShootMore")]
    [InlineData("PI_DRIBBLE", "Dribble")]
    [InlineData("SHOOT_LESS", "ShootLess")]
    public void A_player_instruction_name_becomes_a_title_case_key(string name, string expected)
    {
        Assert.Equal(expected, TacticKeys.PlayerInstructionKey(name));
    }

    private sealed class Plugin(Func<string, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var (status, body) = answer(request.RequestUri!.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
