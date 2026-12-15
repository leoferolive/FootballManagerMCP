using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Staff;

namespace FootballManager.Application.Services;

public interface IStaffService
{
    /// <summary>The user's club's staff and who handles which responsibility when asked for. Reads only.</summary>
    /// <param name="department">Only this department's people: Coaching, Recruitment or Medical (by name, any case).</param>
    /// <param name="includeCoaching">Also the departments' headcounts and limits and the training coaching categories with their coaches.</param>
    Task<Result<ClubStaff>> GetStaffAsync(
        bool includeResponsibilities, bool allTeams, string? department = null, bool includeCoaching = false, CancellationToken cancellationToken = default);
}

public class StaffService(IStaffGameClient gameClient) : IStaffService
{
    public async Task<Result<ClubStaff>> GetStaffAsync(
        bool includeResponsibilities, bool allTeams, string? department = null, bool includeCoaching = false, CancellationToken cancellationToken = default)
    {
        StaffDepartment? filter = null;

        if (!string.IsNullOrWhiteSpace(department))
        {
            // Matched by name: Enum.TryParse would also take a number ("1") or a list ("Coaching,Medical").
            if (Enum.GetNames<StaffDepartment>().FirstOrDefault(name => name.Equals(department.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } known)
            {
                return Result.Fail<ClubStaff>(new ValidationError(
                    nameof(department), [$"Unknown department '{department}'. Use one of {string.Join(", ", Enum.GetNames<StaffDepartment>())}."]));
            }

            filter = Enum.Parse<StaffDepartment>(known);
        }

        ClubStaff staff;

        try
        {
            staff = await gameClient.GetStaffAsync(includeResponsibilities, allTeams, cancellationToken);

            if (includeCoaching || filter is not null)
            {
                await gameClient.AddCoachingAsync(staff, includeCoaching, cancellationToken);
            }
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<ClubStaff>(new GameUnavailableError(exception.Message));
        }

        if (filter is { } wanted)
        {
            // The department is read from the job's type number; a person whose job isn't in any department's quota (the board) has none.
            if (!staff.DepartmentsRead)
            {
                // Without the board's quotas nobody's department is known: the filter would drop everyone for the wrong reason.
                staff.Warnings.Add($"The department filter '{wanted}' wasn't applied: the board's staff quotas couldn't be read, so every person is listed unfiltered.");
            }
            else
            {
                var noJobType = staff.Members.Count(member => member.JobType is null);
                var noDepartment = staff.Members.Count(member => member.JobType is not null && member.Department is null);
                staff.Members = staff.Members.Where(member => member.Department == wanted).ToList();
                staff.Departments = staff.Departments.Where(summary => summary.Department == wanted).ToList();

                if (wanted != StaffDepartment.Coaching)
                {
                    staff.CoachingCategories = [];
                }

                if (noJobType > 0)
                {
                    staff.Warnings.Add($"{noJobType} people came without a job type (not read), so their department is unknown and the filter left them out.");
                }

                if (noDepartment > 0)
                {
                    staff.Warnings.Add($"{noDepartment} people whose job belongs to no department (e.g. the board) are left out by the department filter.");
                }
            }
        }

        if (staff.Members.Count == 0)
        {
            staff.Warnings.Add("The game listed no staff: it may be busy or have no club loaded; ask again in a moment.");
        }

        if (allTeams && !includeResponsibilities)
        {
            staff.Warnings.Add("allTeams only widens the responsibilities read and was ignored: ask with includeResponsibilities=true as well.");
        }

        if (!includeResponsibilities)
        {
            staff.Warnings.Add("Who handles which responsibility (training, tactics, set pieces, scouting, contracts, media...) wasn't asked for "
                               + "(includeResponsibilities=true reads it); don't infer it from job titles.");
        }

        return Result.Ok(staff);
    }
}
