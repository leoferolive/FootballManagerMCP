using System.Text.Json.Serialization;
using FootballManager.Infrastructure.Constants;

namespace FootballManager.Infrastructure.Dtos.Players;

/// <summary>Squad registration details for one competition the club enters.</summary>
internal sealed class BridgeSquadRegistrationDto
{
    [JsonPropertyName(GameConstants.RegistrationCompetitionId)]
    public int? CompetitionId { get; set; }

    [JsonPropertyName(GameConstants.RegistrationCompetitionName)]
    public string? CompetitionName { get; set; }

    [JsonPropertyName(GameConstants.RegistrationIsWindowOpen)]
    public bool? IsWindowOpen { get; set; }

    [JsonPropertyName(GameConstants.RegistrationDaysLeft)]
    public string? RegistrationDaysLeft { get; set; }

    [JsonPropertyName(GameConstants.RegistrationDeadlineDate)]
    public string? DeadlineDate { get; set; }

    [JsonPropertyName(GameConstants.RegistrationMaxSquadSize)]
    public int? MaxSquadSize { get; set; }

    [JsonPropertyName(GameConstants.RegistrationMeetsRules)]
    public bool? CurrentlyMeetsRule { get; set; }

    [JsonPropertyName(GameConstants.RegistrationRegisteredCount)]
    public int? RegisteredPlayersCount { get; set; }

    [JsonPropertyName(GameConstants.RegistrationUnregisteredCount)]
    public int? UnregisteredPlayersCount { get; set; }

    [JsonPropertyName(GameConstants.RegistrationRegisteredPlayers)]
    public List<BridgeReferenceDto>? RegisteredPlayers { get; set; }

    [JsonPropertyName(GameConstants.RegistrationUnregisteredPlayers)]
    public List<BridgeReferenceDto>? UnregisteredPlayers { get; set; }
}
