using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Tactics.Effectiveness;

public class TacticalComplexityResponse
{
    public RatingResponse? Overall { get; set; }
    public RatingResponse? TeamInstructions { get; set; }
    public RatingResponse? PlayerInstructions { get; set; }
    public RatingResponse? OppositionInstructions { get; set; }
}
