using FootballManager.Domain.Players;
using FootballManager.Domain.Tactics;
using FootballManager.Domain.Tactics.Editing;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Dtos.Tactics;
using FootballManager.Infrastructure.Mappings;
using Mapster;

namespace FootballManager.Tests;

// Positions and styles come back as the game's display-language text; these check the English codes and keys that go
// beside them, with values read from an FM27 27.1.1 save in Portuguese (Portugal).
public class PositionLanguageTests
{
    private readonly TypeAdapterConfig _config = new();

    public PositionLanguageTests()
    {
        new MappingConfig().Register(_config);
        new Api.Mappings.MappingConfig().Register(_config);
    }

    // The squad's PositionCombined mask next to the game's PositionCombinedString for the same player.
    [Theory]
    [InlineData(1UL, "GR", new[] { PitchPosition.GK })]
    [InlineData(4UL, "D (D)", new[] { PitchPosition.DR })]
    [InlineData(16UL, "D (C)", new[] { PitchPosition.DC })]
    [InlineData(36UL, "D/DA (D)", new[] { PitchPosition.DR, PitchPosition.WBR })]
    [InlineData(72UL, "D/DA (E)", new[] { PitchPosition.DL, PitchPosition.WBL })]
    [InlineData(144UL, "D (C), MD", new[] { PitchPosition.DC, PitchPosition.DM })]
    [InlineData(1152UL, "MD, M (C)", new[] { PitchPosition.DM, PitchPosition.MC })]
    [InlineData(14336UL, "MO (DEC)", new[] { PitchPosition.AMR, PitchPosition.AML, PitchPosition.AMC })]
    [InlineData(16384UL, "PL (C)", new[] { PitchPosition.ST })]
    public void A_players_position_mask_reads_as_english_codes_beside_the_label(ulong mask, string label, PitchPosition[] codes)
    {
        var player = new BridgePlayerDto { Id = 1, Name = "Fixture", Positions = label, PositionMask = mask }.Adapt<Player>(_config);

        Assert.Equal(label, player.Positions);
        Assert.Equal(codes, player.PositionCodes);
    }

    [Fact]
    public void A_player_without_a_mask_has_no_codes_rather_than_an_empty_list()
    {
        var player = new BridgePlayerDto { Id = 1, Name = "Fixture", Positions = "GR" }.Adapt<Player>(_config);

        Assert.Null(player.PositionCodes);

        var response = player.Adapt<Api.Responses.Players.PlayerResponse>(_config);
        Assert.Null(response.PositionCodes);
    }

    [Fact]
    public void A_slot_position_is_marked_inferred_only_when_it_was_read_off_the_label()
    {
        var inferred = new SlotPosition { Position = new TacticalPosition(PitchPosition.DM, PositionSide.Right), PositionInferred = true };
        var exact = new SlotPosition { Position = new TacticalPosition(PitchPosition.DM, PositionSide.Right) };

        Assert.True(inferred.Adapt<Api.Responses.Tactics.SlotPositionResponse>(_config).PositionInferred);
        Assert.Null(exact.Adapt<Api.Responses.Tactics.SlotPositionResponse>(_config).PositionInferred);
        Assert.Equal("DMR", exact.Adapt<Api.Responses.Tactics.SlotPositionResponse>(_config).Position);
    }

    private static readonly Dictionary<long, string> StyleKeys = new()
    {
        [0] = "ControlPossession",
        [1] = "Gegenpress",
        [2] = "TikiTaka",
        [3] = "VerticalTikiTaka",
        [4] = "WingPlay"
    };

    // TacticalStyleDropdownOptions and TopThreeRecommendedTacticalStyles as the game gave them (ids 2, 3 and 1).
    [Fact]
    public void Recommended_styles_come_with_their_keys_and_labels_best_first()
    {
        var overview = new BridgeTacticOverviewDto
        {
            StyleOptions =
            [
                Style(0, "Controlo da Posse de Bola"), Style(1, "Gegenpress"), Style(2, "Tiki-Taka"),
                Style(3, "Tiki-Taka Vertical"), Style(4, "Jogar pelos Flancos")
            ],
            RecommendedStyles = [2, 3, 1]
        };

        var styles = TacticsBridgeClient.RecommendedStyles(overview, StyleKeys);

        Assert.Equal(
            [new TacticOption("TikiTaka", "Tiki-Taka"), new TacticOption("VerticalTikiTaka", "Tiki-Taka Vertical"), new TacticOption("Gegenpress", "Gegenpress")],
            styles);
    }

    [Fact]
    public void A_recommended_style_the_game_has_no_key_for_is_left_out()
    {
        var overview = new BridgeTacticOverviewDto { StyleOptions = [Style(99, "Novo")], RecommendedStyles = [99, 2] };

        var styles = TacticsBridgeClient.RecommendedStyles(overview, StyleKeys);

        Assert.Equal([new TacticOption("TikiTaka", null)], styles);
    }

    private static Infrastructure.Dtos.BridgeOptionDto Style(long id, string label)
    {
        return new Infrastructure.Dtos.BridgeOptionDto { PropertyValue = id, DisplayValue = label };
    }
}
