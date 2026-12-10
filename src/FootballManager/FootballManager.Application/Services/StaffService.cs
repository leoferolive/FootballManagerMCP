using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Staff;

namespace FootballManager.Application.Services;

public interface IStaffService
{
    /// <summary>The user's club's staff and who handles which responsibility when asked for. Reads only.</summary>
    Task<Result<ClubStaff>> GetStaffAsync(bool includeResponsibilities, bool allTeams, CancellationToken cancellationToken = default);
}

public class StaffService(IStaffGameClient gameClient) : IStaffService
{
    public async Task<Result<ClubStaff>> GetStaffAsync(bool includeResponsibilities, bool allTeams, CancellationToken cancellationToken = default)
    {
        ClubStaff staff;

        try
        {
            staff = await gameClient.GetStaffAsync(includeResponsibilities, allTeams, cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<ClubStaff>(new GameUnavailableError(exception.Message));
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
