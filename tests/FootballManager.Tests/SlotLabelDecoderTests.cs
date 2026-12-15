using FootballManager.Domain.Tactics;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Tests;

public class SlotLabelDecoderTests
{
    // The active tactic (4-1-2-3 DM wide) of an FM27 27.1.1 save in Portuguese (Portugal): each slot's label, as the
    // tactic slots list gives it, and the mask-derived code the active lineup has at the same index.
    private static readonly (string Label, string Code)[] ActivePortuguese =
    [
        ("GR (GR)", "GK"), ("DD (DL)", "DR"), ("DCD (DC)", "DCR"), ("DCE (DC)", "DCL"), ("DE (Al)", "DL"),
        ("MDC (MD)", "DM"), ("MCD (ME)", "MCR"), ("MCE (MO)", "MCL"), ("MOE (AA)", "AML"), ("MOD (AA)", "AMR"),
        ("PLC (AC)", "ST")
    ];

    [Theory]
    // The slot-1 tactic of the same save: only GR, DD, DCD, DCE, MOD, MOE and PLC were in the active one.
    [InlineData("GR (GRC)", "GK")]
    [InlineData("DD (LI)", "DR")]
    [InlineData("DCD (CC)", "DCR")]
    [InlineData("DCE (CC)", "DCL")]
    [InlineData("MDCD (MAA)", "DMR")]
    [InlineData("MDCE (CJR)", "DML")]
    [InlineData("MOC (CJA)", "AMC")]
    [InlineData("MOD (EAI)", "AMR")]
    [InlineData("MOE (AI)", "AML")]
    [InlineData("PLC (AA)", "ST")]
    // The slot-2 tactic: a pair of AMCs.
    [InlineData("MDC (Pi)", "DM")]
    [InlineData("MCD (MC)", "MCR")]
    [InlineData("MOCE (SA)", "AMCL")]
    [InlineData("MOCD (CL)", "AMCR")]
    // Spelled out from the same vocabulary, though no slot of this save has them.
    [InlineData("MD (X)", "MR")]
    [InlineData("ME", "ML")]
    [InlineData("PLCD (X)", "STR")]
    [InlineData("PLCE (X)", "STL")]
    public void Portuguese_labels_of_other_slots_read_as_english_codes(string label, string code)
    {
        var decoder = new SlotLabelDecoder(Calibration(ActivePortuguese));

        Assert.True(TacticalPosition.TryParse(code, out var expected));
        Assert.Equal(expected, decoder.Decode(label));
    }

    // A wing-back isn't played in the active tactic, so nothing says how the game spells it: unresolved, not guessed.
    [Theory]
    [InlineData("DAE (AP)")]
    [InlineData("DAD (AP)")]
    [InlineData("XYZ (AA)")]
    [InlineData("")]
    [InlineData(null)]
    public void What_the_active_tactic_gives_no_clue_to_stays_unresolved(string? label)
    {
        var decoder = new SlotLabelDecoder(Calibration(ActivePortuguese));

        Assert.Null(decoder.Decode(label));
    }

    // In English the labels are the codes themselves (here "DCR (DC)" style), so decoding is the identity.
    [Fact]
    public void English_labels_decode_to_themselves()
    {
        string[] codes = ["GK", "DR", "DCR", "DCL", "DL", "DM", "MCR", "MCL", "AML", "AMR", "ST"];
        var decoder = new SlotLabelDecoder(Calibration(codes.Select(code => ($"{code} (X)", code))));

        foreach (var code in codes.Concat(["DMR", "AMC", "MR", "STL"]))
        {
            Assert.True(TacticalPosition.TryParse(code, out var expected));
            Assert.Equal(expected, decoder.Decode($"{code} (Y)"));
        }
    }

    // A tactic with a back five does show its wing-backs, and from them the others are told.
    [Fact]
    public void Wing_backs_are_read_once_the_active_tactic_has_them()
    {
        (string, string)[] active = [("GR", "GK"), ("DAD", "WBR"), ("DCD", "DCR"), ("DC", "DC"), ("DCE", "DCL"), ("DAE", "WBL")];
        var decoder = new SlotLabelDecoder(Calibration(active));

        Assert.Equal(new TacticalPosition(PitchPosition.WBL), decoder.Decode("DAE (AP)"));
        Assert.Equal(new TacticalPosition(PitchPosition.DC), decoder.Decode("DC (CC)"));
    }

    [Fact]
    public void One_label_for_two_positions_is_left_out()
    {
        (string, string)[] active = [("GR", "GK"), ("DD", "DR"), ("DD", "DL")];
        var decoder = new SlotLabelDecoder(Calibration(active));

        Assert.Null(decoder.Decode("DD (X)"));
    }

    [Fact]
    public void Without_an_active_tactic_nothing_but_exact_matches_resolve()
    {
        var decoder = new SlotLabelDecoder([]);

        Assert.Null(decoder.Decode("GR (GRC)"));
    }

    // The user's active tactic (4-2-3-1) plays no MC, and the slot-2 tactic (4-1-2-2-1) has two: MC is the one central position
    // nothing in the active tactic claims, so its labels are told.
    [Fact]
    public void The_one_central_position_the_active_tactic_never_claims_is_told_from_its_stem()
    {
        (string, string)[] active =
        [
            ("GR (GRC)", "GK"), ("DD (LI)", "DR"), ("DCD (CC)", "DCR"), ("DCE (CC)", "DCL"), ("DAE (AP)", "WBL"),
            ("MDCD (MAA)", "DMR"), ("MOD (Ex)", "AMR"), ("MDCE (CJR)", "DML"), ("MOC (MO)", "AMC"), ("MOE (AI)", "AML"), ("PLC (AA)", "ST")
        ];
        var decoder = new SlotLabelDecoder(Calibration(active));

        Assert.Equal(new TacticalPosition(PitchPosition.MC, PositionSide.Right), decoder.Decode("MCD (MC)"));
        Assert.Equal(new TacticalPosition(PitchPosition.MC, PositionSide.Left), decoder.Decode("MCE (MC)"));
        Assert.Equal(new TacticalPosition(PitchPosition.MC), decoder.Decode("MC (MC)"));
        Assert.Null(decoder.Decode("MD (X)"));
        Assert.Null(decoder.Decode("XYZ (X)"));
    }

    private static IEnumerable<(string?, TacticalPosition?)> Calibration(IEnumerable<(string Label, string Code)> pairs)
    {
        return pairs.Select(pair =>
        {
            Assert.True(TacticalPosition.TryParse(pair.Code, out var position));
            return ((string?)pair.Label, (TacticalPosition?)position);
        });
    }
}
