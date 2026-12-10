using FluentResults;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Staff;

namespace FootballManager.Application.Services;

public interface IStaffService
{
    /// <summary>The user's club's staff and what the game says about who handles which responsibilities. Reads only.</summary>
    Task<Result<ClubStaff>> GetStaffAsync(CancellationToken cancellationToken = default);
}

public class StaffService(IStaffGameClient gameClient) : IStaffService
{
    public async Task<Result<ClubStaff>> GetStaffAsync(CancellationToken cancellationToken = default)
    {
        ClubStaff staff;

        try
        {
            staff = await gameClient.GetStaffAsync(cancellationToken);
        }
        catch (GameUnavailableException exception)
        {
            return Result.Fail<ClubStaff>(new GameUnavailableError(exception.Message));
        }

        if (staff.Members.Count == 0)
        {
            staff.Warnings.Add("The game listed no staff: it may be busy or have no club loaded; ask again in a moment.");
        }

        staff.Warnings.Add("Who handles which responsibility (training, tactics, set pieces, scouting, contracts, media...) isn't read yet; "
                           + "don't infer it from job titles.");

        return Result.Ok(staff);
    }
}
