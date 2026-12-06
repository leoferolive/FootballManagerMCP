using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Tactics.Effectiveness;

public class PlayerAbilityScoresResponse
{
    public RatingResponse? Overall { get; set; }
    public RatingResponse? RoleSuitability { get; set; }
    public RatingResponse? Capability { get; set; }
    public EffectivenessAdviceResponse? Advice { get; set; }
}
