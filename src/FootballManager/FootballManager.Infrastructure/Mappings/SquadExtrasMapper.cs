using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Dtos.Players;

namespace FootballManager.Infrastructure.Mappings;

// What get_squad adds with includeRegistration and includeDiscipline, from the game's own numbers and ids (never its text).
internal static class SquadExtrasMapper
{
    // The game dates what never happened 1 January 1900 (see MappingConfig.BlankYear).
    private const string BlankYear = "1900";

    /// <summary>The active suspensions, and the card tallies of the scopes where no ban is running.</summary>
    public static (List<PlayerSuspension> Suspensions, List<PlayerCardStatus> Discipline) Discipline(List<BridgeBanOverviewDto>? bans)
    {
        var suspensions = new List<PlayerSuspension>();
        var cards = new List<PlayerCardStatus>();

        foreach (var ban in bans ?? [])
        {
            if (ban.BanIsActive == true)
            {
                suspensions.Add(new PlayerSuspension
                {
                    Scope = Text(ban.BanScopeString),
                    BanLength = ban.BanDuration > 0 ? ban.BanDuration : null,
                    CountRemaining = ban.BanCountRemaining > 0 ? ban.BanCountRemaining : null,
                    Duration = Text(ban.BanDurationString),
                    Reason = Text(ban.Reason),
                    Description = Text(ban.Name)
                });
            }
            else if (ban.BanCountCompleted > 0 || ban.BanTotalYellowCards > 0 || ban.BanTotalRedCards > 0)
            {
                cards.Add(new PlayerCardStatus
                {
                    Scope = Text(ban.BanScopeString),
                    YellowCards = ban.BanTotalYellowCards ?? 0,
                    RedCards = ban.BanTotalRedCards ?? 0,
                    CardsToNextBan = ban.BanCountRemaining > 0 ? ban.BanCountRemaining : null,
                    BanThreshold = ban.BanCountTotal > 0 ? ban.BanCountTotal : null,
                    // One card left decides the warning (a number); the game's own sentence is passed on when it sent one.
                    Warning = ban.BanCountRemaining == 1 ? Text(ban.Name) ?? "One card away from a suspension" : null
                });
            }
        }

        return (suspensions, cards);
    }

    public static List<CompetitionRegistration> Competitions(IEnumerable<BridgeSquadRegistrationDto> comps, int? nextCompetitionId)
    {
        return comps.Select(comp => new CompetitionRegistration
        {
            CompetitionId = comp.CompetitionId ?? 0,
            Competition = Text(comp.CompetitionName) ?? string.Empty,
            IsWindowOpen = comp.IsWindowOpen,
            WindowStatus = Text(comp.RegistrationDaysLeft),
            DeadlineDate = Blank(comp.DeadlineDate) ? null : Text(comp.DeadlineDate),
            MaxSquadSize = comp.MaxSquadSize > 0 ? comp.MaxSquadSize : null,
            RegisteredCount = comp.RegisteredPlayersCount,
            UnregisteredCount = comp.UnregisteredPlayersCount,
            MeetsRules = comp.CurrentlyMeetsRule,
            IsNextMatchCompetition = nextCompetitionId is { } next && comp.CompetitionId == next
        }).ToList();
    }

    /// <summary>
    /// A player's status in each competition: in the registered or the unregistered list by his place in the game's database
    /// (the squad row's source index), exempt when in neither (e.g. under-21s) unless he's on trial.
    /// </summary>
    public static List<PlayerRegistration> Registrations(
        int sourceIndex, bool onTrial, IReadOnlyList<BridgeSquadRegistrationDto> comps, IReadOnlyList<CompetitionRegistration> mapped,
        IReadOnlyList<bool> listsRead)
    {
        var result = new List<PlayerRegistration>();

        for (var i = 0; i < comps.Count; i++)
        {
            // A competition whose lists the game left pending or rejected says nothing about anyone: no status, not "exempt".
            if (!listsRead[i])
            {
                continue;
            }

            var status = Has(comps[i].RegisteredPlayers, sourceIndex) ? RegistrationStatus.Registered
                : Has(comps[i].UnregisteredPlayers, sourceIndex) ? RegistrationStatus.Unregistered
                : onTrial ? (RegistrationStatus?)null
                : RegistrationStatus.Exempt;

            if (status is { } resolved)
            {
                result.Add(new PlayerRegistration
                {
                    CompetitionId = mapped[i].CompetitionId,
                    Competition = mapped[i].Competition,
                    Status = resolved,
                    IsNextMatchCompetition = mapped[i].IsNextMatchCompetition
                });
            }
        }

        return result;
    }

    /// <summary>Whether both of a competition's player lists came back (neither pending, rejected nor missing).</summary>
    public static bool ListsRead(BridgeSquadRegistrationDto comp, IEnumerable<string>? pending, IEnumerable<string>? errors)
    {
        var missing = (pending ?? []).Concat(errors ?? []);

        return comp.RegisteredPlayers is not null && comp.UnregisteredPlayers is not null
               && !missing.Any(path => path is Constants.GameConstants.RegistrationRegisteredPlayers or Constants.GameConstants.RegistrationUnregisteredPlayers);
    }

    private static bool Has(List<Dtos.BridgeReferenceDto>? references, int index)
    {
        return references?.Any(reference => reference.Index == index) == true;
    }

    private static bool Blank(string? date)
    {
        return string.IsNullOrWhiteSpace(date) || date.Contains(BlankYear, StringComparison.Ordinal);
    }

    private static string? Text(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
