using Asp.Versioning;
using FootballManager.Api.Extensions;
using FootballManager.Api.Responses.Players;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace FootballManager.Api.Controllers;

[ApiController]
[ApiVersion(Versions.V1)]
[Route("api/v{version:apiVersion}/[controller]")]
public class SquadController(ISquadService squadService) : ControllerBase
{
    /// <summary>The user's first-team squad, read live from the running game.</summary>
    /// <param name="includeAttributes">Add each player's visible attributes.</param>
    /// <param name="includeHidden">Add hidden attributes and current/potential ability (masked without the In-Game Editor).</param>
    /// <param name="includeStats">Add each player's numbers this season (goals, xG, key passes, ...).</param>
    /// <param name="statGroups">
    /// Add each player's numbers for these groups (repeat the parameter): shooting, creating, passing, defending,
    /// pressing, aerial, physical, goalkeeping, discipline. Per 90 minutes, with "usage" (appearances, minutes, whether the game
    /// tracked him in detail) always added; under 90 minutes there's only "usage".
    /// </param>
    /// <param name="playerIds">Only these players, by FM id (repeat the parameter); ids not in the squad come back as a warning.</param>
    /// <param name="positions">Only players who can play one of these positions, by FM's English codes (repeat the parameter).</param>
    /// <param name="includeContracts">
    /// Add each player's contract and transfer situation: its kind and term, end date, wage ({amount, display}), value, asking price ({amount}), transfer status, whether a renewal can be offered and how many offers
    /// other clubs have on him.
    /// </param>
    /// <param name="includeLoanedOut">
    /// Add a "loanedOut" list: the club's players on loan at other clubs (not in "players"), each with loanClub and loanEndDate, plus the contract,
    /// attributes and stats the other options ask for.
    /// </param>
    /// <param name="includeRegistration">
    /// Add the squad's registration per competition (window, deadline, counts) and each player's status in each (Registered, Unregistered, Exempt);
    /// nextMatch then also flags a player not registered for the competition of the next match. Costs two more reads.
    /// </param>
    /// <param name="includeDiscipline">
    /// Add each player's active suspensions (scope, matches left) and his cards per scope with the cards left to the next ban and a warning when one is left.
    /// </param>
    [HttpGet]
    public async Task<Results<Ok<SquadResponse>, ProblemHttpResult>> GetAsync(
        [FromQuery] bool includeAttributes = false,
        [FromQuery] bool includeHidden = false,
        [FromQuery] bool includeStats = false,
        [FromQuery] List<string>? statGroups = null,
        [FromQuery] List<int>? playerIds = null,
        [FromQuery] List<string>? positions = null,
        [FromQuery] bool includeContracts = false,
        [FromQuery] bool includeLoanedOut = false,
        [FromQuery] bool includeRegistration = false,
        [FromQuery] bool includeDiscipline = false,
        CancellationToken cancellationToken = default)
    {
        var result = await squadService.GetSquadAsync(
            includeAttributes, includeHidden, includeStats, statGroups, playerIds, positions, includeContracts, includeLoanedOut, includeRegistration, includeDiscipline, cancellationToken);
        return result.ToGetResult<Squad, SquadResponse>(s => s.Adapt<SquadResponse>());
    }
}
