using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Tactics.Effectiveness;

public class NextMatchScoresResponse
{
    public RatingResponse? Overall { get; set; }
    public EffectivenessAdviceResponse? Advice { get; set; }
}
