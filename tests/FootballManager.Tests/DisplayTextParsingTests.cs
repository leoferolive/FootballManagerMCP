using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Tests;

public class DisplayTextParsingTests
{
    [Theory]
    [InlineData("63 jogadores", 63)]
    [InlineData("14 players", 14)]
    [InlineData("1 jogador", 1)]
    [InlineData("0 jogadores", 0)]
    [InlineData("12", 12)]
    [InlineData("1.234 jogadores", 1234)]
    [InlineData("1,234 players", 1234)]
    [InlineData("1 234 joueurs", 1234)]
    [InlineData("1 234 joueurs", 1234)]
    [InlineData("1 234 joueurs", 1234)]
    [InlineData("12.345.678 jogadores", 12345678)]
    [InlineData("1.5 jogadores", 1)]
    [InlineData("2,5 players", 2)]
    [InlineData("1.2345 jogadores", 1)]
    [InlineData("1234 players", 1234)]
    public void The_leading_number_is_read_with_its_thousands_separators(string text, int expected)
    {
        Assert.Equal(expected, DisplayNumbers.Leading(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sem jogadores")]
    public void Text_without_a_number_has_none(string? text)
    {
        Assert.Null(DisplayNumbers.Leading(text));
    }
}
