using McpServer.Tools;
using ModelContextProtocol;

namespace FootballManager.Tests;

public class CareerNotesToolTests
{
    private const string OpenSave = """{"save":{"loaded":true,"loading":false,"name":"Ituano - FM27"},"career":{"date":"2028-09-12"}}""";
    private const string NoSave = """{"save":{"loaded":false},"plugin":{"reachable":false}}""";

    private static HttpClient Client(string status, out RouteHandler handler)
    {
        handler = new RouteHandler(_ => status);
        return new HttpClient(handler) { BaseAddress = new Uri("http://api.test") };
    }

    [Fact]
    public async Task Save_and_season_default_to_the_open_save_and_the_year_of_the_game_date()
    {
        var (save, season) = await CareerNotesFormat.ResolveAsync(Client(OpenSave, out _), null, null, default);

        Assert.Equal("Ituano - FM27", save);
        Assert.Equal("2028", season);
    }

    [Fact]
    public async Task Explicit_values_work_without_asking_the_game()
    {
        var client = Client(NoSave, out var handler);

        var (save, season) = await CareerNotesFormat.ResolveAsync(client, " Outro ", "2027", default);

        Assert.Equal("Outro", save);
        Assert.Equal("2027", season);
        Assert.Empty(handler.Paths);
    }

    [Fact]
    public async Task Only_the_missing_one_is_taken_from_the_game()
    {
        var (save, season) = await CareerNotesFormat.ResolveAsync(Client(OpenSave, out _), "Outro", null, default);

        Assert.Equal("Outro", save);
        Assert.Equal("2028", season);
    }

    [Fact]
    public async Task The_word_save_asks_for_the_save_level_file_and_needs_no_season()
    {
        var (save, season) = await CareerNotesFormat.ResolveAsync(Client(OpenSave, out _), null, "save", default);

        Assert.Equal("Ituano - FM27", save);
        Assert.Null(season);
    }

    [Fact]
    public async Task With_the_game_closed_and_nothing_passed_the_error_says_what_to_pass()
    {
        var exception = await Assert.ThrowsAsync<McpException>(() => CareerNotesFormat.ResolveAsync(Client(NoSave, out _), null, null, default));

        Assert.Contains("pass save", exception.Message);

        var onlySeason = await Assert.ThrowsAsync<McpException>(() => CareerNotesFormat.ResolveAsync(Client(NoSave, out _), "Ituano", null, default));

        Assert.Contains("pass season", onlySeason.Message);
    }
}
