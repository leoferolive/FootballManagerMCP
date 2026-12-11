using System.Text.Json.Serialization;

namespace FootballManager.Infrastructure.Dtos;

/// <summary>
/// A reference to a game record as the plugin writes it, e.g. {"$ref": "Person", "index": 610092}. The index is the
/// record's place in the game's database, the same for every reference to it.
/// </summary>
internal sealed class BridgeReferenceDto
{
    [JsonPropertyName("$ref")]
    public string? Type { get; set; }

    public int? Index { get; set; }

    /// <summary>The ids that identify a record without a database index, e.g. a filter rule's Type and Index.</summary>
    public Dictionary<string, System.Text.Json.JsonElement>? Ids { get; set; }
}
