using FootballManager.Domain.Scouting;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Tests;

public class FocusDatesTests
{
    // As the pt-PT game writes them: day first, the month a Portuguese abbreviation.
    [Theory]
    [InlineData("20/6/2028", "Começou a 20 de Jun de 2028", 2028, 6, 20)]
    [InlineData("8/7/2028", "Começou a 8 de Jul de 2028", 2028, 7, 8)]
    [InlineData("4/6/2028", "Começou a 4 de Jun de 2028", 2028, 6, 4)]
    [InlineData("7/5/2028", "Começou a 7 de Mai de 2028", 2028, 5, 7)]
    public void A_day_first_date_is_read_from_the_long_text(string shortText, string longText, int year, int month, int day)
    {
        Assert.Equal(new DateOnly(year, month, day), FocusDates.Parse(shortText, longText));
    }

    // As an English game writes them: month first in the US order, day first in the British one.
    [Theory]
    [InlineData("7/8/2028", "Started on 8 Jul 2028", 2028, 7, 8)]
    [InlineData("7/8/2028", "Started on Aug 7, 2028", 2028, 8, 7)]
    [InlineData("6/20/2028", "Started on Jun 20, 2028", 2028, 6, 20)]
    public void A_month_first_date_is_read_from_the_long_text(string shortText, string longText, int year, int month, int day)
    {
        Assert.Equal(new DateOnly(year, month, day), FocusDates.Parse(shortText, longText));
    }

    [Theory]
    [InlineData("20/6/2028")]
    [InlineData("6/20/2028")]
    public void A_part_above_twelve_settles_the_order_without_the_long_text(string shortText)
    {
        Assert.Equal(new DateOnly(2028, 6, 20), FocusDates.Parse(shortText, null));
    }

    [Fact]
    public void The_same_day_and_month_needs_no_order()
    {
        Assert.Equal(new DateOnly(2028, 7, 7), FocusDates.Parse("7/7/2028", null));
    }

    [Fact]
    public void An_ambiguous_date_the_long_text_cannot_settle_is_null()
    {
        Assert.Null(FocusDates.Parse("8/7/2028", null));
        Assert.Null(FocusDates.Parse("8/7/2028", "Started on 2028"));
        Assert.Null(FocusDates.Parse("8/7/2028", "Started on 3 Jul 2028"));
        Assert.Null(FocusDates.Parse("8/7/2028", "From 8 Jul to 9 Aug 2028"));
    }

    [Theory]
    [InlineData("8/7/2028", "Started 7 days ago")]
    [InlineData("8/7/2028", "Started on 8 Jul 2027")]
    [InlineData("8/7/2028", "Started on 8 Jul 2028, 9 weeks ago")]
    [InlineData("2028/07/08", "Started on 9 Jul 2028")]
    [InlineData("20/6/2028", "Started on 19 Jun 2028")]
    [InlineData("٨/٧/٢٠٢٨", "Started on 8 Jul 2028")]
    [InlineData("8/7/20281234567890123456789", null)]
    [InlineData("99999999999/7/2028", null)]
    public void Text_that_contradicts_or_cannot_be_read_is_null_and_never_throws(string shortText, string? longText)
    {
        Assert.Null(FocusDates.Parse(shortText, longText));
    }

    [Fact]
    public void A_year_first_date_agreeing_with_the_long_text_is_read()
    {
        Assert.Equal(new DateOnly(2028, 7, 8), FocusDates.Parse("2028/07/08", "Started on 8 Jul 2028"));
    }

    [Fact]
    public void A_year_first_date_is_year_month_day()
    {
        Assert.Equal(new DateOnly(2028, 7, 8), FocusDates.Parse("2028/07/08", null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Unknown")]
    [InlineData("31/2/2028")]
    [InlineData("1/1")]
    public void Text_that_is_not_a_real_date_is_null(string? shortText)
    {
        Assert.Null(FocusDates.Parse(shortText, "Começou a 31 de Fev de 2028"));
    }

    [Fact]
    public void A_focus_maps_to_an_iso_date_and_keeps_the_game_text()
    {
        var config = new TypeAdapterConfig();
        new Infrastructure.Mappings.MappingConfig().Register(config);
        var dto = new BridgeRecruitmentFocusDto { Id = 11, Name = "GR", Created = "20/6/2028", CreatedLong = "Começou a 20 de Jun de 2028" };

        var focus = dto.Adapt<RecruitmentFocus>(config);

        Assert.Equal(new DateOnly(2028, 6, 20), focus.Created);
        Assert.Equal("20/6/2028", focus.CreatedText);
    }

    // The log compares the game's text, which is in one language for the life of the process, not the parsed date.
    [Fact]
    public void A_removed_focus_still_shown_is_recognised_by_its_name_and_date_text()
    {
        var log = new RemovedFocusLog();
        log.Add(new RecruitmentFocus { Id = 11, Name = "GR", Created = new DateOnly(2028, 6, 20), CreatedText = "20/6/2028" });
        var shown = new RecruitmentFocus { Id = 11, Name = "GR", Created = null, CreatedText = "20/6/2028" };
        var newer = new RecruitmentFocus { Id = 11, Name = "GR", CreatedText = "21/6/2028" };

        log.Flag([shown]);
        log.Flag([newer]);

        Assert.True(shown.ShowsRemovedFocus);
        Assert.False(newer.ShowsRemovedFocus);
    }

    // The Deck's save can hold a focus with the same id, name and date as one removed on the PC: it is the Deck's own.
    [Fact]
    public void A_removed_focus_is_remembered_per_target()
    {
        var log = new RemovedFocusLog();
        log.Add(new RecruitmentFocus { Id = 11, Name = "GR", CreatedText = "20/6/2028" }, "pc");
        var onPc = new RecruitmentFocus { Id = 11, Name = "GR", CreatedText = "20/6/2028" };
        var onDeck = new RecruitmentFocus { Id = 11, Name = "GR", CreatedText = "20/6/2028" };

        log.Flag([onPc], "pc");
        log.Flag([onDeck], "deck");

        Assert.True(onPc.ShowsRemovedFocus);
        Assert.False(onDeck.ShowsRemovedFocus);
    }
}
