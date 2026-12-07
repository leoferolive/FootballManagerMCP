using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FootballManager.Infrastructure.Serialization;

// A season's figure comes as a number, as the text of one ("4": some career totals) or as "-" (no appearances), and as
// null when the game has none; this reads a number or numeric text as the number, and anything else as no value.
internal sealed class LenientNumberJsonConverter : JsonConverter<double?>
{
    public override double? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                return reader.GetDouble();
            case JsonTokenType.String:
                return double.TryParse(reader.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                    ? number
                    : null;
            default:
                reader.Skip();
                return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, double? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteNumberValue(value.Value);
        }
    }
}
