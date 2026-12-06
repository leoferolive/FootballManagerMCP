using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Tactics.Effectiveness;

public class TacticalAreaResponse
{
    public RatingResponse? Understanding { get; set; }
    public RatingResponse? MatchExposure { get; set; }
    public RatingResponse? TrainingContribution { get; set; }
}
