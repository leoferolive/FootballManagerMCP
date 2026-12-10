using System.Text.Json.Serialization;

namespace McpServer.Tools;

/// <summary>The per-90 stat groups get_squad and get_team can add; typed so the tool's schema lists the allowed values.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StatGroup>))]
public enum StatGroup
{
    [JsonStringEnumMemberName("shooting")]
    Shooting,

    [JsonStringEnumMemberName("creating")]
    Creating,

    [JsonStringEnumMemberName("passing")]
    Passing,

    [JsonStringEnumMemberName("defending")]
    Defending,

    [JsonStringEnumMemberName("pressing")]
    Pressing,

    [JsonStringEnumMemberName("aerial")]
    Aerial,

    [JsonStringEnumMemberName("physical")]
    Physical,

    [JsonStringEnumMemberName("goalkeeping")]
    Goalkeeping,

    [JsonStringEnumMemberName("discipline")]
    Discipline
}
