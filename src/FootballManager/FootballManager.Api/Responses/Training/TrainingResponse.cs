namespace FootballManager.Api.Responses.Training;

public class TrainingResponse
{
    public string? Schedule { get; set; }
    public List<TrainingWeekResponse> Weeks { get; set; } = [];
    public List<TrainingSessionCategoryResponse> SessionTypes { get; set; } = [];
    public List<TrainingOptionResponse> FocusOptions { get; set; } = [];
    public List<TrainingOptionResponse> IntensityOptions { get; set; } = [];
    public List<TrainingOptionResponse> OutOfPossessionRoleOptions { get; set; } = [];

    /// <summary>The positions and in-possession roles outfield players can train; only with includePositionOptions.</summary>
    public List<PositionChoiceResponse>? PositionOptions { get; set; }

    /// <summary>The same for goalkeepers; only with includePositionOptions.</summary>
    public List<PositionChoiceResponse>? GoalkeeperPositionOptions { get; set; }

    public List<PlayerTrainingResponse> Players { get; set; } = [];
}
