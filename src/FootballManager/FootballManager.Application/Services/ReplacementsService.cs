using FluentResults;
using FootballManager.Application.ResultErrors;
using FootballManager.Domain.Common;
using FootballManager.Domain.Percentiles;
using FootballManager.Domain.Players;
using FootballManager.Domain.Replacements;
using FootballManager.Domain.Scouting;

namespace FootballManager.Application.Services;

public interface IReplacementsService
{
    /// <summary>One of the user's players set against candidates who produce about as much on his group's stats and cost less. Reads only.</summary>
    Task<Result<ReplacementAudit>> FindReplacementsAsync(ReplacementsQuery query, CancellationToken cancellationToken = default);
}

/// <param name="PlayerId">FM id of the incumbent, a player of the user's squad.</param>
/// <param name="Source">Where candidates come from; null for the league.</param>
/// <param name="Competition">For the league source: the competition whose clubs are read; null for the user's league.</param>
/// <param name="PositionGroup">The group compared in; null for the incumbent's default group.</param>
/// <param name="MinMinutes">Season minutes a candidate needs; null for the percentiles' default.</param>
/// <param name="Metrics">The stats compared; null for the group's default set.</param>
/// <param name="MinProduction">The share of the incumbent's production a candidate needs, in percent (50 to 150); null for 90.</param>
/// <param name="MaxWageRatio">Candidates cost less than this times the incumbent's wage (0.1 to 2); null for 1.</param>
/// <param name="MaxAge">Candidates are at most this old.</param>
/// <param name="Limit">Most candidates listed (1 to 30); null for 10.</param>
/// <param name="IncludeUnknownCost">Also list candidates whose cost is unknown (no ratio is given for them).</param>
/// <param name="RankBy">"production" (default) or "cost".</param>
/// <param name="CandidatesRead">For a scouting source: most players read (10 to 200); null for 100.</param>
/// <param name="Squad">
/// A squad of the user's club (key, id or name, as for get_squad) whose players are the candidates, instead of a league or a scouting
/// list; null for none. The incumbent is still a player of the first team.
/// </param>
public sealed record ReplacementsQuery(
    int PlayerId,
    ReplacementSource? Source = null,
    string? Competition = null,
    string? PositionGroup = null,
    int? MinMinutes = null,
    IReadOnlyList<string>? Metrics = null,
    double? MinProduction = null,
    double? MaxWageRatio = null,
    int? MaxAge = null,
    int? Limit = null,
    bool IncludeUnknownCost = false,
    string? RankBy = null,
    int? CandidatesRead = null,
    string? Squad = null);

// The incumbent's per-90 values on his group's stats are the yardstick; a candidate's production is the mean of his ratios to
// them (capped), so the question is "who gives me 90% of this, for less?". Cost is only used as a ratio of raw wages (the
// unit cancels) and quoted by its display; how sure the cost is (known, estimated, unknown) goes on every candidate, as
// the game hides what the user's scouting doesn't know of players of other clubs.
public class ReplacementsService(ISquadService squadService, IPercentilesService percentilesService, IScoutingService scoutingService)
    : IReplacementsService
{
    public const double DefaultMinProduction = 90;
    public const double LowestMinProduction = 50;
    public const double HighestMinProduction = 150;
    public const double DefaultMaxWageRatio = 1;
    public const int DefaultLimit = 10;
    public const int MaxLimit = 30;
    public const int DefaultCandidatesRead = 100;
    public const int MaxCandidatesRead = 200;
    public const string RankByProduction = "production";
    public const string RankByCost = "cost";

    /// <summary>A candidate needs at least this many of the stats compared (fewer when the incumbent has fewer).</summary>
    public const int MinMetrics = 3;

    public async Task<Result<ReplacementAudit>> FindReplacementsAsync(ReplacementsQuery query, CancellationToken cancellationToken = default)
    {
        var options = Check(query);

        if (options.IsFailed)
        {
            return options.ToResult<ReplacementAudit>();
        }

        var (source, minProduction, maxWageRatio, limit, rankByCost, group, specs) = options.Value;

        var squad = await squadService.GetSquadAsync(
            includeContracts: true, statGroups: Enum.GetNames<PlayerStatGroup>(), cancellationToken: cancellationToken);

        if (squad.IsFailed)
        {
            return squad.ToResult<ReplacementAudit>();
        }

        var incumbent = squad.Value.Players.FirstOrDefault(p => p.Id == query.PlayerId);

        if (incumbent is null)
        {
            return Result.Fail<ReplacementAudit>(new ValidationError(
                "playerId", [$"No player with id {query.PlayerId} is in the user's squad. Ids come from get_squad; the incumbent is one of the squad's players."]));
        }

        var playGroup = group ?? PositionGroups.Default(incumbent);

        if (playGroup is not { } positionGroup)
        {
            return Result.Fail<ReplacementAudit>(new ValidationError(
                "positionGroup", [$"The game gave no positions for {incumbent.Name}: ask for a positionGroup."]));
        }

        var minMinutes = query.MinMinutes ?? PercentilesService.DefaultMinMinutes;
        var warnings = new List<string>(squad.Value.Warnings ?? []);
        var squadIds = squad.Value.Players.Select(p => p.Id).ToHashSet();
        var keys = query.Metrics is { Count: > 0 } ? query.Metrics : null;
        var audit = new ReplacementAudit
        {
            Source = source,
            MinMinutes = minMinutes,
            MinProduction = minProduction,
            MaxWageRatio = maxWageRatio,
            PositionGroup = positionGroup,
            Incumbent = new ReplacementIncumbent { PlayerId = incumbent.Id, Name = incumbent.Name }
        };

        List<Candidate> candidates;
        List<(string Key, bool LowerIsBetter, double? Value, bool AllEqual)> metrics;
        PeerMetricsPlayer? reference = null;

        if (source == ReplacementSource.League)
        {
            var peers = await percentilesService.GetPeerMetricsAsync(
                new PeerMetricsQuery(positionGroup, query.Competition, minMinutes, keys, incumbent), cancellationToken);

            if (peers.IsFailed)
            {
                return peers.ToResult<ReplacementAudit>();
            }

            var pool = peers.Value;
            reference = pool.Reference;
            audit.Competition = pool.Competition;
            audit.Date = pool.Date;
            warnings.AddRange(pool.Warnings);

            if (reference is { TeamId: -1 })
            {
                warnings.Add(
                    $"{incumbent.Name}'s club isn't in {pool.Competition}: his numbers come from his own league and are set against this one's players as they are. " +
                    "Per-90 numbers of different leagues aren't level-adjusted (the league's level and style set what a number is worth), so read productionRatio as rough.");
            }

            metrics = pool.Metrics
                .Select((m, i) => (m.Key, m.LowerIsBetter, reference?.Values[i], m.AllEqual))
                .ToList();
            candidates = pool.Players
                .Where(p => !squadIds.Contains(p.PlayerId))
                .Select(p => new Candidate(
                    p.PlayerId, p.Name, p.Age, p.Team, p.Minutes, p.Values, p.PerformanceScore, p.Contract, p.ClubWageUnanswered, null, null, null))
                .ToList();
        }
        else if (source == ReplacementSource.Squad)
        {
            var read = await SquadCandidatesAsync(query.Squad!, positionGroup, minMinutes, specs, incumbent, warnings, cancellationToken);

            if (read.IsFailed)
            {
                return read.ToResult<ReplacementAudit>();
            }

            (candidates, metrics) = read.Value;
        }
        else
        {
            var read = await ScoutedCandidatesAsync(source, positionGroup, minMinutes, query.CandidatesRead ?? DefaultCandidatesRead, specs, incumbent, squadIds, warnings, cancellationToken);

            if (read.IsFailed)
            {
                return read.ToResult<ReplacementAudit>();
            }

            (candidates, metrics) = read.Value;
        }

        audit.Metrics = metrics.Select(m => new ReplacementMetric
        {
            Key = m.Key,
            LowerIsBetter = m.LowerIsBetter,
            IncumbentValue = m.Value is { } v ? Math.Round(v, 3) : null,
            Used = Usable(m),
            Reason = Reason(m)
        }).ToList();

        var used = metrics.Select((m, i) => (m, i)).Where(x => Usable(x.m)).ToList();

        if (used.Count == 0)
        {
            return Result.Fail<ReplacementAudit>(new ValidationError(
                "playerId", [$"{incumbent.Name} has no stat above 0 among those of {positionGroup} to compare (too few minutes, or the game doesn't track them for him). " +
                             "Try another positionGroup or ask for the stats with metrics."]));
        }

        var cost = CostBenefitService.CostWage(incumbent);
        audit.Incumbent.Age = incumbent.Age;
        audit.Incumbent.Minutes = incumbent.StatGroups?.Usage.Minutes ?? 0;
        audit.Incumbent.Wage = cost?.Wage;
        audit.Incumbent.WageBasis = cost?.Basis;
        audit.Incumbent.ContractEndDate = incumbent.Contract?.EndDate;
        audit.Incumbent.PerformanceScore = reference?.PerformanceScore is { } score ? Math.Round(score, 1) : null;

        if (cost is null)
        {
            warnings.Add($"The game gave no wage for {incumbent.Name}, so no cost can be compared: candidates are ranked by production only and carry no wageVsIncumbent.");
        }

        var needed = Math.Max(Math.Min(MinMetrics, used.Count), (used.Count + 1) / 2);
        audit.MetricsNeeded = needed;
        var rows = new List<ReplacementCandidate>();
        audit.CandidatesRead = candidates.Count;

        foreach (var candidate in candidates.Where(c => query.MaxAge is not { } oldest || c.Age is null || c.Age <= oldest))
        {
            var ratios = new List<ReplacementMetricRatio>();

            foreach (var (m, i) in used)
            {
                if (candidate.Values[i] is { } value)
                {
                    ratios.Add(new ReplacementMetricRatio { Key = m.Key, Value = Math.Round(value, 3), Ratio = Ratio(m.LowerIsBetter, m.Value!.Value, value) });
                }
            }

            if (ratios.Count < needed)
            {
                continue;
            }

            audit.Comparable++;
            var production = ratios.Average(r => r.Ratio) * 100;

            if (production < minProduction)
            {
                continue;
            }

            audit.Qualified++;
            rows.Add(Describe(candidate, ratios, production, cost));
        }

        var affordable = new List<ReplacementCandidate>();

        foreach (var row in rows)
        {
            if (cost is null)
            {
                affordable.Add(row);
            }
            else if (row.WageVsIncumbent is { } ratio)
            {
                if (ratio < maxWageRatio)
                {
                    affordable.Add(row);
                }
            }
            else if (query.IncludeUnknownCost)
            {
                affordable.Add(row);
            }
            else
            {
                audit.LeftOutUnknownCost++;
            }
        }

        audit.Matching = affordable.Count;

        // Known and estimated costs first by the order asked for, unknown ones last.
        var ordered = affordable
            .OrderBy(c => c.WageVsIncumbent is null ? 1 : 0)
            .ThenBy(c => rankByCost ? c.WageVsIncumbent ?? 0 : 0)
            .ThenByDescending(c => c.ProductionRatio)
            .ThenBy(c => c.WageVsIncumbent ?? double.MaxValue)
            .Take(limit)
            .ToList();

        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Rank = i + 1;
        }

        audit.Candidates = ordered;
        warnings.AddRange(Notes(audit, source, cost?.Basis));

        if (PercentileMetrics.AsksForAllanEffort(specs))
        {
            warnings.Add(PercentileMetrics.AllanEffortWarning);
        }

        audit.Warnings = warnings;
        return Result.Ok(audit);
    }

    private sealed record Candidate(
        int Id, string Name, int? Age, string? Team, int Minutes, List<double?> Values, double? PerformanceScore, PlayerContract? Contract,
        bool ClubWageUnanswered, MoneyValue? MinWage, MoneyValue? MaxWage, string? RangeText);

    private static IEnumerable<string> Notes(ReplacementAudit audit, ReplacementSource source, string? incumbentBasis)
    {
        if (audit.CandidatesRead == 0)
        {
            yield return source == ReplacementSource.League
                ? $"No player of {audit.Competition} who can play {audit.PositionGroup} has {audit.MinMinutes}+ minutes (outside the user's squad)."
                : source == ReplacementSource.Squad
                    ? $"No player of the squad can play {audit.PositionGroup} with {audit.MinMinutes}+ minutes and detailed season numbers (see the warnings for who was left out)."
                    : "The scouting list gave no player to compare (none with the minutes asked for, or none rated best in this position group).";
        }

        if (audit.LeftOutUnknownCost > 0)
        {
            yield return $"{audit.LeftOutUnknownCost} qualified player(s) are left out because the game gave no cost for them (fog of war): ask with includeUnknownCost to see them.";
        }

        if (audit.Candidates.Any(c => c.CostConfidence == ReplacementAudit.CostConfidenceEstimated))
        {
            yield return "costConfidence 'estimated' is the midpoint of the scouts' wage-demand range: what he would ask the user's club, not what he is paid now, and wide while he is little scouted.";
        }

        if (audit.Candidates.Any(c => c.CostConfidence == ReplacementAudit.CostConfidenceKnown)
            && audit.Candidates.Any(c => c.CostConfidence == ReplacementAudit.CostConfidenceEstimated))
        {
            yield return "known is the wage he is paid now at his club, usually lower than what he would ask in a transfer (estimated), so known candidates look cheaper: " +
                         "wageVsIncumbent, maxWageRatio and rankBy 'cost' favour them over the estimated ones.";
        }

        if (incumbentBasis is { } basis
            && audit.Candidates.Any(c => c.WageBasis is { } other && other != basis && other != ReplacementAudit.ScoutRangeMidpoint))
        {
            yield return $"The incumbent's wage is on the '{basis}' basis while some candidates' is on another ('club' or 'fullContract'): those ratios compare a club's share with a whole contract.";
        }

        if (source == ReplacementSource.Squad)
        {
            yield return "Candidates are players of the squad asked for (a squad of the user's club: the first team, the reserves or a youth team), compared on their own season numbers (no percentile among peers, no level adjustment): " +
                         "the game doesn't say which division that squad plays in, and a youth or reserve league's numbers aren't worth the first team's, so read productionRatio as rough. " +
                         "Their wage is what the club pays them now, not what the incumbent's replacement would cost.";
        }
        else if (source != ReplacementSource.League)
        {
            yield return "Scouting candidates are placed in the group by the position the scouts rate them best in, and compared on the stats only (no percentile among peers). " +
                         "They play in any league, and per-90 numbers of different leagues aren't level-adjusted, so read productionRatio as rough.";
        }
    }

    private static Result<(ReplacementSource Source, double MinProduction, double MaxWageRatio, int Limit, bool RankByCost, PositionGroup? Group, List<MetricSpec>? Specs)> Check(
        ReplacementsQuery query)
    {
        var errors = new List<ValidationError>();
        PositionGroup? group = null;
        List<MetricSpec>? specs = null;
        var fromSquad = !string.IsNullOrWhiteSpace(query.Squad);
        var effective = fromSquad ? ReplacementSource.Squad : query.Source ?? ReplacementSource.League;

        if (!fromSquad && query.Source == ReplacementSource.Squad)
        {
            errors.Add(new ValidationError("source", ["Squad is chosen with the squad parameter: pass squad (key, id or name) instead."]));
        }

        if (fromSquad && query.Source is { } given && given != ReplacementSource.Squad)
        {
            errors.Add(new ValidationError("source", [$"squad is a source of its own: leave source out (or Squad) when a squad is asked for, not {given}."]));
        }

        if (query.PlayerId <= 0)
        {
            errors.Add(new ValidationError("playerId", ["Give the FM id of a player of the user's squad (from get_squad)."]));
        }

        var minProduction = query.MinProduction ?? DefaultMinProduction;

        if (double.IsNaN(minProduction) || minProduction is < LowestMinProduction or > HighestMinProduction)
        {
            errors.Add(new ValidationError("minProduction", [$"minProduction runs from {LowestMinProduction:0} to {HighestMinProduction:0} (percent of the incumbent's production)."]));
        }

        var maxWageRatio = query.MaxWageRatio ?? DefaultMaxWageRatio;

        if (double.IsNaN(maxWageRatio) || maxWageRatio is < 0.1 or > 2)
        {
            errors.Add(new ValidationError("maxWageRatio", ["maxWageRatio runs from 0.1 to 2 (candidates cost less than this times the incumbent's wage)."]));
        }

        var limit = query.Limit ?? DefaultLimit;

        if (limit is < 1 or > MaxLimit)
        {
            errors.Add(new ValidationError("limit", [$"limit runs from 1 to {MaxLimit}."]));
        }

        if (query.CandidatesRead is < 10 or > MaxCandidatesRead)
        {
            errors.Add(new ValidationError("candidatesRead", [$"candidatesRead runs from 10 to {MaxCandidatesRead}."]));
        }

        if (query.MaxAge is < 15 or > 50)
        {
            errors.Add(new ValidationError("maxAge", ["maxAge runs from 15 to 50."]));
        }

        if (query.MinMinutes is < 0 or > PercentilesService.MaxMinMinutes)
        {
            errors.Add(new ValidationError("minMinutes", [$"minMinutes runs from 0 to {PercentilesService.MaxMinMinutes}."]));
        }

        var rankBy = (query.RankBy ?? RankByProduction).Trim();

        if (!rankBy.Equals(RankByProduction, StringComparison.OrdinalIgnoreCase) && !rankBy.Equals(RankByCost, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new ValidationError("rankBy", [$"rankBy is '{RankByProduction}' or '{RankByCost}'."]));
        }

        if (query.PositionGroup is { } text)
        {
            group = Enum.GetValues<PositionGroup>().Select(g => (PositionGroup?)g).FirstOrDefault(g => g.ToString()!.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));

            if (group is null)
            {
                errors.Add(new ValidationError("positionGroup", [$"'{text}' isn't a position group. Use any of: {string.Join(", ", Enum.GetValues<PositionGroup>())}."]));
            }
        }

        if (query.Metrics is { Count: > 0 } keys)
        {
            var unknown = keys.Where(key => PercentileMetrics.Resolve(key) is null).ToList();

            if (keys.Count > PercentilesService.MaxMetrics)
            {
                errors.Add(new ValidationError("metrics", [$"Ask for at most {PercentilesService.MaxMetrics} metrics."]));
            }
            else if (unknown.Count > 0)
            {
                errors.Add(new ValidationError(
                    "metrics",
                    [$"Unknown metric(s) or season totals: {string.Join(", ", unknown)}. Use a per-90 stat key such as 'pressuresCompletedPer90', or a composite: " +
                     $"{string.Join(", ", PercentileMetrics.CompositeNames)}."]));
            }
            else if (effective != ReplacementSource.League
                     && keys.Any(PercentileMetrics.NeedsTeam))
            {
                errors.Add(new ValidationError(
                    "metrics",
                    [$"{string.Join(", ", PercentileMetrics.TeamContextNames)} need the player's whole team as context, which only source league reads: use defensiveActionsPer90, combinedAttackingActionsPer90 or another source."]));
            }
            else
            {
                specs = keys.Select(key => PercentileMetrics.Resolve(key)!).DistinctBy(m => m.Key).ToList();
            }
        }

        return errors.Count > 0
            ? Result.Fail<(ReplacementSource, double, double, int, bool, PositionGroup?, List<MetricSpec>?)>(errors)
            : Result.Ok((effective, minProduction, maxWageRatio, limit,
                rankBy.Equals(RankByCost, StringComparison.OrdinalIgnoreCase), group, specs));
    }

    private async Task<Result<(List<Candidate> Candidates, List<(string Key, bool LowerIsBetter, double? Value, bool AllEqual)> Metrics)>> ScoutedCandidatesAsync(
        ReplacementSource source, PositionGroup group, int minMinutes, int read, List<MetricSpec>? named, Player incumbent, HashSet<int> squadIds, List<string> warnings,
        CancellationToken cancellationToken)
    {
        var scouting = source switch
        {
            ReplacementSource.Shortlist => ScoutingSource.Shortlist,
            ReplacementSource.Search => ScoutingSource.Search,
            _ => ScoutingSource.Recommendations
        };

        var list = await scoutingService.GetPlayersAsync(
            scouting, limit: read, statGroups: Enum.GetNames<PlayerStatGroup>(), minMinutes: minMinutes, includeContract: true,
            cancellationToken: cancellationToken);

        if (list.IsFailed)
        {
            return list.ToResult<(List<Candidate>, List<(string, bool, double?, bool)>)>();
        }

        warnings.AddRange(list.Value.Warnings ?? []);

        var specs = named ?? PercentileMetrics.DefaultsFor(group).Select(key => PercentileMetrics.Resolve(key)!).ToList();
        var none = new PeerPool("scouting", null, 0, []);
        var self = new PeerPlayer(
            incumbent.Id, incumbent.Name, -1, string.Empty, PositionGroups.Of(incumbent), PositionGroups.Default(incumbent),
            incumbent.StatGroups?.Usage.Minutes ?? 0, incumbent.StatGroups);
        var metrics = specs.Select(spec => (spec.Key, spec.LowerIsBetter, spec.Value(self, none), false)).ToList();
        var candidates = new List<Candidate>();
        var elsewhere = 0;
        var untracked = 0;

        foreach (var player in list.Value.Players.Where(p => p.Id != incumbent.Id && !squadIds.Contains(p.Id)))
        {
            if (player.BestPosition is not { } best || PositionGroups.Of(best.Position) != group)
            {
                elsewhere++;
                continue;
            }

            if (player.StatGroups is null || player.StatGroups.Usage.Detailed == false)
            {
                untracked++;
                continue;
            }

            var peer = new PeerPlayer(
                player.Id, player.Name, 0, player.Club ?? string.Empty, [group], group, player.StatGroups.Usage.Minutes, player.StatGroups, player.Age,
                player.Contract, player.ClubWageUnanswered);
            candidates.Add(new Candidate(
                player.Id, player.Name, player.Age, player.Club, peer.Minutes, specs.Select(spec => spec.Value(peer, none)).ToList(), null,
                player.Contract, player.ClubWageUnanswered, player.MinWage, player.MaxWage, player.Wage));
        }

        if (elsewhere > 0)
        {
            warnings.Add($"{elsewhere} scouted player(s) are left out: the position the scouts rate them best in isn't in the {group} group (or the game gave none).");
        }

        if (untracked > 0)
        {
            warnings.Add($"{untracked} scouted player(s) are left out: the game has no detailed season numbers for them (too few minutes, or a league it doesn't track).");
        }

        if (list.Value.Total > list.Value.Players.Count)
        {
            warnings.Add($"Only {list.Value.Players.Count} of the list's {list.Value.Total} players were read (candidatesRead {read}).");
        }

        return Result.Ok((candidates, metrics));
    }

    // The candidates are the players of another squad of the club, read with their season numbers (every stat group) and compared on
    // the stats only, as scouted ones are: no league's clubs hold them, so there is no pool to rank among.
    private async Task<Result<(List<Candidate> Candidates, List<(string Key, bool LowerIsBetter, double? Value, bool AllEqual)> Metrics)>> SquadCandidatesAsync(
        string squadName, PositionGroup group, int minMinutes, List<MetricSpec>? named, Player incumbent, List<string> warnings,
        CancellationToken cancellationToken)
    {
        var squad = await squadService.GetSquadAsync(
            includeStats: true, statGroups: Enum.GetNames<PlayerStatGroup>(), includeContracts: true, squad: squadName, cancellationToken: cancellationToken);

        if (squad.IsFailed)
        {
            return squad.ToResult<(List<Candidate>, List<(string, bool, double?, bool)>)>();
        }

        warnings.AddRange((squad.Value.Warnings ?? []).Where(w => !warnings.Contains(w)));

        var specs = named ?? PercentileMetrics.DefaultsFor(group).Select(key => PercentileMetrics.Resolve(key)!).ToList();
        var none = new PeerPool("squad", null, 0, []);
        var self = PercentilesService.PeerOf(incumbent);
        var metrics = specs.Select(spec => (spec.Key, spec.LowerIsBetter, spec.Value(self, none), false)).ToList();
        var candidates = new List<Candidate>();
        var elsewhere = 0;
        var untracked = 0;
        var tooFew = 0;

        foreach (var player in squad.Value.Players.Where(p => p.Id != incumbent.Id))
        {
            if (!PositionGroups.Of(player).Contains(group))
            {
                elsewhere++;
                continue;
            }

            // Detailed null is the game's "little or no time played": no tracked numbers either, so he is counted, never dropped silently.
            if (player.StatGroups is null || player.StatGroups.Usage.Detailed != true)
            {
                untracked++;
                continue;
            }

            if (player.StatGroups.Usage.Minutes < minMinutes || player.StatGroups.Usage.Minutes == 0)
            {
                tooFew++;
                continue;
            }

            var peer = PercentilesService.PeerOf(player);
            candidates.Add(new Candidate(
                player.Id, player.Name, player.Age, squad.Value.TeamName, peer.Minutes, specs.Select(spec => spec.Value(peer, none)).ToList(), null,
                player.Contract, player.ClubWageUnanswered, null, null, null));
        }

        if (elsewhere > 0)
        {
            warnings.Add($"{elsewhere} player(s) of the squad are left out: they can't play {group} (or the game gave no positions for them).");
        }

        if (untracked > 0)
        {
            warnings.Add($"{untracked} player(s) of the squad are left out: the game has no detailed season numbers for them (unread, too little time played for the game to track, or a league it doesn't track).");
        }

        if (tooFew > 0)
        {
            warnings.Add($"{tooFew} player(s) of the squad are left out: under {Math.Max(minMinutes, 1)} season minute(s) (lower minMinutes to see them; their numbers are then rough).");
        }

        return Result.Ok((candidates, metrics));
    }

    private static bool Usable((string Key, bool LowerIsBetter, double? Value, bool AllEqual) metric)
    {
        return metric is { Value: > 0, AllEqual: false };
    }

    private static string? Reason((string Key, bool LowerIsBetter, double? Value, bool AllEqual) metric)
    {
        if (metric.Value is null)
        {
            return "the game has no value for the incumbent";
        }

        if (metric.AllEqual)
        {
            return "every peer has the same value (the game doesn't track it in this league)";
        }

        return metric.Value > 0 ? null : "the incumbent's value isn't above 0, so no ratio against it";
    }

    /// <summary>A candidate's value against the incumbent's, from 0 to <see cref="ReplacementAudit.MaxMetricRatio"/> (1 = the same).</summary>
    internal static double Ratio(bool lowerIsBetter, double incumbent, double candidate)
    {
        double ratio;

        if (lowerIsBetter)
        {
            ratio = candidate <= 0 ? ReplacementAudit.MaxMetricRatio : incumbent / candidate;
        }
        else
        {
            ratio = candidate / incumbent;
        }

        return Math.Round(Math.Clamp(ratio, 0, ReplacementAudit.MaxMetricRatio), 3);
    }

    private static ReplacementCandidate Describe(Candidate candidate, List<ReplacementMetricRatio> ratios, double production, (MoneyValue Wage, string Basis)? incumbentCost)
    {
        var known = CostBenefitService.CostWage(candidate.Contract, candidate.ClubWageUnanswered);
        MoneyValue? wage = known?.Wage;
        var basis = known?.Basis;
        var confidence = known is null ? ReplacementAudit.CostConfidenceUnknown : ReplacementAudit.CostConfidenceKnown;

        // The scouts' range: both ends when they have them, else the one end they have (a fully scouted player's two are the same).
        var ends = new[] { candidate.MinWage?.Amount, candidate.MaxWage?.Amount }.OfType<decimal>().Where(a => a > 0).ToList();

        if (known is null && ends.Count > 0)
        {
            wage = new MoneyValue { Amount = ends.Average(), Display = candidate.RangeText };
            basis = ReplacementAudit.ScoutRangeMidpoint;
            confidence = ReplacementAudit.CostConfidenceEstimated;
        }

        return new ReplacementCandidate
        {
            PlayerId = candidate.Id,
            Name = candidate.Name,
            Age = candidate.Age,
            Team = candidate.Team,
            Minutes = candidate.Minutes,
            ProductionRatio = Math.Round(production, 1),
            MetricsCompared = ratios.Count,
            MinMetricRatio = ratios.Count > 0 ? ratios.Min(r => r.Ratio) : 0,
            MetricRatios = ratios,
            PerformanceScore = candidate.PerformanceScore is { } score ? Math.Round(score, 1) : null,
            CostConfidence = confidence,
            Wage = wage,
            WageBasis = basis,
            WageRange = candidate.RangeText,
            WageVsIncumbent = wage?.Amount is { } amount && incumbentCost?.Wage.Amount is { } paid and > 0 ? Math.Round((double)(amount / paid), 4) : null,
            Value = candidate.Contract?.Value,
            ContractEndDate = candidate.Contract?.EndDate
        };
    }
}
