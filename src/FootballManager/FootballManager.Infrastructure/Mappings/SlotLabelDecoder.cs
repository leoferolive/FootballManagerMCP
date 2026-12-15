using FootballManager.Domain.Tactics;

namespace FootballManager.Infrastructure.Mappings;

// The game labels an inactive tactic slot's positions as text in its display language ("MDCD (MAA)" in pt-PT) and gives
// no mask for them: PositionValue ignores which tactic it's asked about. The active tactic, though, shows each slot in
// both forms at the same index, the label and the mask. This reads the label's vocabulary off the active tactic, so
// there's no table per language, and spells out the labels the active tactic doesn't use.
//
// A label's position part ("MDCD" of "MDCD (MAA)") is built the same way in every language seen so far:
//   - a wide position is its family's word and a side letter: pt-PT "DD" = D + D (right), "DE" = D + E (left), "MOE" =
//     MO + E; English "DR", "AML";
//   - a central position is a stem ("DC", "MDC", "PLC"), and with a side letter after it the left or right slot of a
//     line of two or three ("DCD" = DCR, "MDCD" = DMR);
//   - the stem of a family is its word and a centre piece ("DC" = D + C, "MOC" = MO + C), shared by the families.
// What can't be spelled out from what the active tactic shows (a wing-back no one in it plays as) stays unresolved,
// and so does a spelling that two positions would share: a wrong code is worse than none.
internal sealed class SlotLabelDecoder
{
    // Each central position with the wide ones either side of it in its line.
    private static readonly (PitchPosition Centre, PitchPosition Right, PitchPosition Left)[] Families =
    [
        (PitchPosition.DC, PitchPosition.DR, PitchPosition.DL),
        (PitchPosition.MC, PitchPosition.MR, PitchPosition.ML),
        (PitchPosition.AMC, PitchPosition.AMR, PitchPosition.AML)
    ];

    // Every pair of wide positions, right then left: those of the families, and the wing-backs.
    private static readonly (PitchPosition Right, PitchPosition Left)[] Wide =
    [
        (PitchPosition.DR, PitchPosition.DL), (PitchPosition.MR, PitchPosition.ML), (PitchPosition.AMR, PitchPosition.AML),
        (PitchPosition.WBR, PitchPosition.WBL)
    ];

    private readonly Dictionary<string, TacticalPosition> positions = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? right;
    private readonly string? left;
    private readonly string? piece;

    /// <param name="calibration">The active tactic's slots: the game's label for each, and the position it really is.</param>
    public SlotLabelDecoder(IEnumerable<(string? Label, TacticalPosition? Position)> calibration)
    {
        var known = Calibrated(calibration);
        var tokens = known.GroupBy(entry => entry.Value).ToDictionary(group => group.Key, group => group.First().Key);

        (right, left) = SideLetters(tokens);
        var stems = Stems(tokens, right, left);
        var words = Words(tokens, right, left);
        piece = FillFamilies(stems, words);

        // What the active tactic shows is certain; what's spelled out from it only counts where it's unambiguous.
        foreach (var (token, position) in known)
        {
            positions[token] = position;
        }

        if (right is not null && left is not null)
        {
            Collect(SpelledOut(stems, words, right, left).Where(entry => !known.ContainsKey(entry.Token)));
        }
    }

    /// <summary>The position a slot's label stands for, or null when it can't be told.</summary>
    public TacticalPosition? Decode(string? label)
    {
        var token = Token(label);

        if (token is null)
        {
            return null;
        }

        return positions.TryGetValue(token, out var position) ? position : Unclaimed(token);
    }

    // A central position the active tactic doesn't play (and so shows no label of) can still be told when it is the only
    // central position nothing in the active tactic claims: its label is then the one stem the vocabulary has no position for,
    // "MC" or "MC" and a side letter (pt-PT "MCD", "MCE"). The stem must be a family's, ending with the centre piece the
    // active tactic's own families share ("DC", "MOC" end with "C"): a wide label ("MD") isn't one.
    private TacticalPosition? Unclaimed(string token)
    {
        if (right is null || left is null || piece is null)
        {
            return null;
        }

        var claimed = positions.Values.Select(position => position.Position).ToHashSet();
        var free = TacticalPosition.All.Where(position => position.Side == PositionSide.Centre).Select(position => position.Position)
            .Where(position => TacticalPosition.CanHaveSide(position) && !claimed.Contains(position))
            .ToList();

        if (free.Count != 1)
        {
            return null;
        }

        var side = PositionSide.Centre;
        var stem = token;

        foreach (var (letter, candidate) in new[] { (right, PositionSide.Right), (left, PositionSide.Left) })
        {
            if (token.Length > letter.Length + piece.Length && token.EndsWith(letter, StringComparison.OrdinalIgnoreCase)
                && token[..^letter.Length].EndsWith(piece, StringComparison.OrdinalIgnoreCase))
            {
                side = candidate;
                stem = token[..^letter.Length];
            }
        }

        // Two spellings of the same stem are two slots of one line, the slots whose side the game tells by the letter.
        return stem.Length > piece.Length && stem.EndsWith(piece, StringComparison.OrdinalIgnoreCase)
            ? new TacticalPosition(free[0], side)
            : null;
    }

    /// <summary>The label's position part: "MDCD" of "MDCD (MAA)", which goes on with the role's abbreviation.</summary>
    public static string? Token(string? label)
    {
        var text = label?.Trim();

        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var end = text.IndexOf(" (", StringComparison.Ordinal);
        return end < 0 ? text : text[..end].Trim();
    }

    // A label that two different positions are seen with can't be trusted.
    private static Dictionary<string, TacticalPosition> Calibrated(IEnumerable<(string? Label, TacticalPosition? Position)> calibration)
    {
        var known = new Dictionary<string, TacticalPosition>(StringComparer.OrdinalIgnoreCase);
        var conflicting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (label, position) in calibration)
        {
            var token = Token(label);

            if (token is null || position is null)
            {
                continue;
            }

            if (known.TryGetValue(token, out var seen) && seen != position)
            {
                conflicting.Add(token);
            }

            known[token] = position;
        }

        foreach (var token in conflicting)
        {
            known.Remove(token);
        }

        return known;
    }

    // The letters that tell the right slot of a line from the left one: the one character the labels of, say, DCR and DCL
    // differ by. Only when every line seen agrees.
    private static (string? Right, string? Left) SideLetters(Dictionary<TacticalPosition, string> tokens)
    {
        HashSet<(string Right, string Left)> letters = [];

        foreach (var position in TacticalPosition.All.Where(position => position.Side == PositionSide.Right))
        {
            if (tokens.TryGetValue(position, out var right)
                && tokens.TryGetValue(position with { Side = PositionSide.Left }, out var left)
                && right.Length > 1 && right.Length == left.Length && right[..^1] == left[..^1] && right[^1] != left[^1])
            {
                letters.Add((right[^1..], left[^1..]));
            }
        }

        return letters.Count == 1 ? letters.First() : (null, null);
    }

    // What a central position is called alone, from its own label or from its sided slots' (less the side letter).
    private static Dictionary<PitchPosition, string> Stems(
        Dictionary<TacticalPosition, string> tokens, string? right, string? left)
    {
        var stems = new Dictionary<PitchPosition, string>();

        foreach (var position in TacticalPosition.All.Where(position => TacticalPosition.CanHaveSide(position.Position)))
        {
            if (!tokens.TryGetValue(position, out var token))
            {
                continue;
            }

            var letter = position.Side switch
            {
                PositionSide.Right => right,
                PositionSide.Left => left,
                _ => string.Empty
            };

            if (letter is not null && token.Length > letter.Length && token.EndsWith(letter, StringComparison.OrdinalIgnoreCase))
            {
                stems.TryAdd(position.Position, token[..^letter.Length]);
            }
        }

        return stems;
    }

    // What a family's wide positions begin with: "D" of DD and DE, "MO" of MOD and MOE.
    private static Dictionary<PitchPosition, string> Words(Dictionary<TacticalPosition, string> tokens, string? right, string? left)
    {
        var words = new Dictionary<PitchPosition, string>();

        if (right is null || left is null)
        {
            return words;
        }

        foreach (var (rightPosition, leftPosition) in Wide)
        {
            foreach (var (position, letter) in new[] { (rightPosition, right), (leftPosition, left) })
            {
                if (tokens.TryGetValue(new TacticalPosition(position), out var token)
                    && token.Length > letter.Length && token.EndsWith(letter, StringComparison.OrdinalIgnoreCase))
                {
                    words.TryAdd(rightPosition, token[..^letter.Length]);
                }
            }
        }

        return words;
    }

    // A family's stem is its word and a centre piece ("DC" = D + C, "MOC" = MO + C), when every family seen agrees: a family
    // no one plays in the active tactic gets the one it lacks from that.
    private static string? FillFamilies(Dictionary<PitchPosition, string> stems, Dictionary<PitchPosition, string> words)
    {
        var pieces = Families
            .Where(family => stems.TryGetValue(family.Centre, out var stem) && words.TryGetValue(family.Right, out var word)
                && stem.Length > word.Length && stem.StartsWith(word, StringComparison.OrdinalIgnoreCase))
            .Select(family => stems[family.Centre][words[family.Right].Length..])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (pieces.Count != 1)
        {
            return null;
        }

        foreach (var (centre, right, _) in Families)
        {
            if (!stems.ContainsKey(centre) && words.TryGetValue(right, out var word))
            {
                stems[centre] = word + pieces[0];
            }
            else if (!words.ContainsKey(right) && stems.TryGetValue(centre, out var stem)
                && stem.Length > pieces[0].Length && stem.EndsWith(pieces[0], StringComparison.OrdinalIgnoreCase))
            {
                words[right] = stem[..^pieces[0].Length];
            }
        }

        return pieces[0];
    }

    // Every label the stems and words make: a stem alone and with either side letter, a word with either side letter.
    private static IEnumerable<(string Token, TacticalPosition Position)> SpelledOut(
        Dictionary<PitchPosition, string> stems, Dictionary<PitchPosition, string> words, string right, string left)
    {
        foreach (var (position, stem) in stems)
        {
            yield return (stem, new TacticalPosition(position));
            yield return (stem + right, new TacticalPosition(position, PositionSide.Right));
            yield return (stem + left, new TacticalPosition(position, PositionSide.Left));
        }

        foreach (var (rightPosition, leftPosition) in Wide)
        {
            if (words.TryGetValue(rightPosition, out var word))
            {
                yield return (word + right, new TacticalPosition(rightPosition));
                yield return (word + left, new TacticalPosition(leftPosition));
            }
        }
    }

    // A label two different positions would share is left out altogether.
    private void Collect(IEnumerable<(string Token, TacticalPosition Position)> candidates)
    {
        var collected = new Dictionary<string, TacticalPosition>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (token, position) in candidates)
        {
            if (collected.TryGetValue(token, out var seen) && seen != position)
            {
                ambiguous.Add(token);
            }

            collected[token] = position;
        }

        foreach (var (token, position) in collected.Where(entry => !ambiguous.Contains(entry.Key)))
        {
            positions[token] = position;
        }
    }
}
