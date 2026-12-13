using System.Globalization;
using System.Text.Json;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Matches;

/// <summary>
/// The values of one row of a live match list, by the path asked: the match players' rows answer under "player." (the item
/// is a record whose player they belong to) when read as a list, and bare when read one by one, so a value is looked up
/// under either. A value the game didn't send reads as missing.
/// </summary>
internal sealed class BridgeRowValues : Dictionary<string, JsonElement>
{
    private JsonElement? Find(string path)
    {
        if (TryGetValue(path, out var value) || TryGetValue(LiveMatchConstants.OfPlayer(path), out value))
        {
            return value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : value;
        }

        return null;
    }

    public string? Text(string path) => Find(path) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public double? Number(string path)
    {
        return Find(path) switch
        {
            { ValueKind: JsonValueKind.Number } value => value.GetDouble(),
            { ValueKind: JsonValueKind.String } value
                when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
            _ => null
        };
    }

    /// <summary>A whole value that doesn't fit a double exactly (the game's role masks run to 2^56 and more); a bool or text reads as missing.</summary>
    public ulong? ULong(string path) =>
        Find(path) is { ValueKind: JsonValueKind.Number } value && value.TryGetUInt64(out var number) ? number : null;

    public int? Int(string path) => Number(path) is { } number ? (int)Math.Round(number) : null;

    public bool Flag(string path) => Find(path) is { ValueKind: JsonValueKind.True };

    /// <summary>Whether the row says anything at all: a row the game answered with nothing has no values.</summary>
    public bool IsEmpty => Count == 0;
}
