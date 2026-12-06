using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FootballManager.Api.Responses.Common;

/// <summary>
/// Writes a <see cref="RatingResponse"/> as the game's text by default and as a number or {min, max} in numeric mode
/// (<see cref="RatingFormat"/>). Reads any of the three, so a client can deserialize either answer.
/// </summary>
public sealed class RatingResponseConverter : JsonConverter<RatingResponse>
{
    public override void Write(Utf8JsonWriter writer, RatingResponse value, JsonSerializerOptions options)
    {
        if (!RatingFormat.Numeric)
        {
            writer.WriteStringValue(value.Display);
        }
        else if (value.IsExact)
        {
            writer.WriteNumberValue(value.Max);
        }
        else
        {
            writer.WriteStartObject();
            writer.WriteNumber("min", value.Min);
            writer.WriteNumber("max", value.Max);
            writer.WriteEndObject();
        }
    }

    public override RatingResponse? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                var exact = ReadInt(ref reader);
                return new RatingResponse { Min = exact, Max = exact };
            case JsonTokenType.String:
                return ParseText(reader.GetString());
            case JsonTokenType.StartObject:
                int? min = null, max = null;
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    var name = reader.GetString();
                    reader.Read();
                    if (string.Equals(name, "min", StringComparison.OrdinalIgnoreCase))
                    {
                        min = ReadInt(ref reader);
                    }
                    else if (string.Equals(name, "max", StringComparison.OrdinalIgnoreCase))
                    {
                        max = ReadInt(ref reader);
                    }
                    else
                    {
                        reader.Skip();
                    }
                }

                return min is { } low && max is { } high
                    ? Checked(low, high)
                    : throw new JsonException("A rating range needs both min and max.");
            default:
                throw new JsonException("A rating is a number, a {min, max} object or the game's text.");
        }
    }

    private static RatingResponse ParseText(string? text)
    {
        var parts = (text ?? "").Split('-');
        if (parts.Length is 1 or 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var min)
            && int.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var max))
        {
            return Checked(min, max);
        }

        throw new JsonException($"'{text}' is not a rating.");
    }

    private static int ReadInt(ref Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var value)
            ? value
            : throw new JsonException("A rating is made of whole numbers.");

    private static RatingResponse Checked(int min, int max) =>
        min <= max ? new RatingResponse { Min = min, Max = max } : throw new JsonException("A rating range can't have min above max.");
}
