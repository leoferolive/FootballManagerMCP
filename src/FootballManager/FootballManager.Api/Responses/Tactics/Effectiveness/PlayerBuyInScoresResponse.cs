using FootballManager.Api.Responses.Common;

namespace FootballManager.Api.Responses.Tactics.Effectiveness;

public class PlayerBuyInScoresResponse
{
    public RatingResponse? Overall { get; set; }
    public RatingResponse? ManagerSupport { get; set; }
    public RatingResponse? ManagerTendencies { get; set; }
    public RatingResponse? Relationships { get; set; }
    public EffectivenessAdviceResponse? Advice { get; set; }
}
