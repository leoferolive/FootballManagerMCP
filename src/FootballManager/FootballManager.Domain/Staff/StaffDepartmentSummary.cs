namespace FootballManager.Domain.Staff;

/// <summary>Headcount, board limit and vacancies for one staff department. Vacancies and BoardFeedback are the game's text.</summary>
public class StaffDepartmentSummary
{
    public StaffDepartment Department { get; set; }
    /// <summary>Null when the game didn't answer it.</summary>
    public int? Count { get; set; }
    public int? MaxAllowed { get; set; }
    public string? Vacancies { get; set; }
    public string? BoardFeedback { get; set; }
}
