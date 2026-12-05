using FootballManager.Api.Responses.Writes;

namespace FootballManager.Api.Responses.Scouting;

public class FocusRemovalResponse : PlannedWriteResponse
{
    public bool Applied { get; set; }
    public required RecruitmentFocusResponse Focus { get; set; }
}
