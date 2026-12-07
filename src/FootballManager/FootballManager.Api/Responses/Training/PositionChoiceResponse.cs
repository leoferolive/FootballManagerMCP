namespace FootballManager.Api.Responses.Training;

public class PositionChoiceResponse
{
    public string Position { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public List<RoleChoiceResponse> Roles { get; set; } = [];
}

public class RoleChoiceResponse
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}
