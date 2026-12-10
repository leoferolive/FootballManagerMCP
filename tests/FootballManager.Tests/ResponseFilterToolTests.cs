using McpServer.Tools;
using NSubstitute;

namespace FootballManager.Tests;

/// <summary>How the response-filter parameters (#13) reach the API: unset ones add nothing, so the default answers don't change.</summary>
public class ResponseFilterToolTests
{
    private readonly RecordingHandler _handler = new("{}");
    private readonly IHttpClientFactory _factory = Substitute.For<IHttpClientFactory>();

    public ResponseFilterToolTests()
    {
        _factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(_handler) { BaseAddress = new Uri("http://localhost:5120") });
    }

    private string Sent => _handler.Requests.Single().Uri!.PathAndQuery;

    [Fact]
    public async Task Matches_without_filters_ask_as_before()
    {
        await MatchesTools.GetMatches(_factory);

        Assert.Equal("/api/v1/matches?includeFriendlies=false", Sent);
    }

    [Fact]
    public async Task Matches_filters_are_sent_and_escaped()
    {
        await MatchesTools.GetMatches(_factory, last: 5, competition: "Série B", from: "2026-01-01", to: "2026-02-01", includeUpcoming: false);

        Assert.Equal(
            "/api/v1/matches?includeFriendlies=false&last=5&competition=S%C3%A9rie%20B&from=2026-01-01&to=2026-02-01&includeUpcoming=false",
            Sent);
    }

    [Fact]
    public async Task Tactics_without_filters_ask_as_before()
    {
        await TacticsTools.GetTactics(_factory);

        Assert.Equal("/api/v1/tactics", Sent);
    }

    [Fact]
    public async Task Tactics_filters_are_sent()
    {
        await TacticsTools.GetTactics(_factory, slot: 2, includeRoleOptions: false);

        Assert.Equal("/api/v1/tactics?slot=2&includeRoleOptions=false", Sent);
    }

    [Fact]
    public async Task Tactics_set_pieces_are_asked_for_only_when_wanted()
    {
        await TacticsTools.GetTactics(_factory, includeSetPieces: true);

        Assert.Equal("/api/v1/tactics?includeSetPieces=true", Sent);
    }

    [Fact]
    public async Task Squad_filters_repeat_the_parameter()
    {
        await SquadTools.GetSquad(_factory, playerIds: [10, 20], positions: ["DL", "WBL"]);

        Assert.Equal(
            "/api/v1/squad?includeAttributes=false&includeHidden=false&includeStats=false&playerIds=10&playerIds=20&positions=DL&positions=WBL",
            Sent);
    }
}
