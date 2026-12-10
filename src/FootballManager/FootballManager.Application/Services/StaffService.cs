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

        if (!staff.Responsibilities.Available)
        {
            staff.Warnings.Add("Who handles each responsibility (training, tactics, set pieces, scouting, contracts, media...) "
                               + "couldn't be read: the game answers it only while its staff responsibilities screen is open. "
                               + "Don't assume it from the jobs listed; ask the user to open that screen and ask again.");
        }

        return Result.Ok(staff);
    }
}
