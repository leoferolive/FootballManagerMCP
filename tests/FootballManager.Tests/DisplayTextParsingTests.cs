using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Tests;

// The game writes ranks, sizes and counts as text in its display language. These pin the texts captured from the game
// in European Portuguese (FM27 27.1.1) and English, so a change of parsing can't silently break either.
public class DisplayTextParsingTests
{
    private readonly TypeAdapterConfig _config = new();

    public DisplayTextParsingTests()
    {
        new MappingConfig().Register(_config);
    }

    [Fact]
    public void Portuguese_ranks_read_with_their_ordinal_sign_and_ties_repeat_the_rank_above()
    {
        // As the stats screen sent them: a "=" for each player tied with the one above.
        var ranks = CompetitionsBridgeClient.Ranks(["1º", "2º", "=", "=", "5º", "6º", "=", "=", "=", "=", "=", "12º"]);

        Assert.Equal([1, 2, 2, 2, 5, 6, 6, 6, 6, 6, 6, 12], ranks);
    }

    [Fact]
    public void English_ranks_read_with_their_suffix()
    {
        Assert.Equal([1, 2, 2, 4, 11, 22, 33], CompetitionsBridgeClient.Ranks(["1st", "2nd", "=", "4th", "11th", "22nd", "33rd"]));
    }

    [Fact]
    public void A_blank_rank_repeats_the_one_above_and_an_empty_list_has_no_ranks()
    {
        Assert.Equal([3, 3, 3], CompetitionsBridgeClient.Ranks(["3º", "", null]));
        Assert.Empty(CompetitionsBridgeClient.Ranks([]));
    }

    [Theory]
    [InlineData("63 jogadores", 63)]
    [InlineData("1 jogador", 1)]
    [InlineData("14 players", 14)]
    [InlineData("14 joueurs", 14)]
    [InlineData("0 jogadores", 0)]
    [InlineData("Jogadores: 7", 7)] // synthetic: not a text seen from the game, only the digits-after-words edge
    [InlineData("12", 12)]
    [InlineData("1.234 jogadores", 1234)]
    [InlineData("1,234 players", 1234)]
    [InlineData("1 234 joueurs", 1234)]
    [InlineData("1\u00A0234 joueurs", 1234)]
    [InlineData("1\u202F234 joueurs", 1234)]
    [InlineData("1\u2009234 joueurs", 1234)]
    [InlineData("1'234 jogadores", 1234)] // Swiss
    [InlineData("1\u2019234 jogadores", 1234)]
    [InlineData("12.345.678 jogadores", 12345678)]
    [InlineData("1234 players", 1234)]
    [InlineData("1.5 jogadores", 1)] // a decimal is not a thousands group: only exactly three digits after the separator are
    [InlineData("2,5 players", 2)]
    [InlineData("1.2345 jogadores", 1)]
    public void A_shortlists_size_is_the_first_number_in_its_text(string count, int expected)
    {
        Assert.Equal(expected, Shortlist(count).Players);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sem jogadores")]
    public void A_shortlist_size_without_a_number_is_unknown(string? count)
    {
        Assert.Null(Shortlist(count).Players);
    }

    [Fact]
    public void A_shortlist_keeps_its_name_and_whether_it_is_the_default()
    {
        var shortlist = new BridgeShortlistDto { DisplayString = "(Predefinida)", CountString = "63 jogadores", IsDefault = true }.Adapt<Shortlist>(_config);

        Assert.Equal("(Predefinida)", shortlist.Name);
        Assert.True(shortlist.IsDefault);
        Assert.False(new BridgeShortlistDto { DisplayString = "Laterais", CountString = "2 jogadores" }.Adapt<Shortlist>(_config).IsDefault);
    }

    [Theory]
    [InlineData("Editar Pesquisa", 0, 0, null)]
    [InlineData("Edit Search", 0, 0, null)]
    [InlineData("Editar Pesquisa (3)", 1, 1, 1)]
    [InlineData("Edit Search (3)", 1, 1, 1)]
    [InlineData("Editar Pesquisa (2)", 1, 1, null)]
    [InlineData("Editar Pesquisa (5)", 0, 0, 5)]
    [InlineData("Editar Pesquisa (x)", 0, 0, null)]
    [InlineData("Editar Pesquisa ()", 0, 0, null)]
    [InlineData("Editar Pesquisa )3(", 0, 0, null)]
    [InlineData("", 0, 0, null)]
    [InlineData(null, 0, 0, null)]
    public void The_count_of_other_conditions_is_the_number_in_brackets_less_those_read_one_by_one(string? label, int quick, int rules, int? expected)
    {
        var filters = new BridgeSearchFiltersDto
        {
            State = new BridgeSearchStateDto { EditFilterLabel = label },
            QuickFilters = [.. Enumerable.Repeat(SearchQuickFilter.HomeGrown, quick)],
            Rules = [.. Enumerable.Range(0, rules).Select(_ => new BridgeSearchRuleDto())]
        };

        Assert.Equal(expected, filters.Adapt<PlayerSearchFilters>(_config).OtherConditions);
    }

    private Shortlist Shortlist(string? count)
    {
        return new BridgeShortlistDto { DisplayString = "L", CountString = count }.Adapt<Shortlist>(_config);
    }
}
