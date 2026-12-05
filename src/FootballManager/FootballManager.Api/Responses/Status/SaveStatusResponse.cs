namespace FootballManager.Api.Responses.Status;

public class SaveStatusResponse
{
    public bool Loaded { get; set; }
    public bool Loading { get; set; }
    public string? Name { get; set; }
    public bool IsInvestigationSave { get; set; }
}
