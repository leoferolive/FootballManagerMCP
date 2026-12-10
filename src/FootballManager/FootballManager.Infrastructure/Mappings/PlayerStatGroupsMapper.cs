using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Serialization;

namespace FootballManager.Infrastructure.Mappings;

// Turns a player's stat paths into the groups asked for. A rate is worked out from the game's total and the minutes
// wherever there is a total, because the game zeroes its own per-90 figures for a player with few minutes. A zero is
// then a real zero: the game measured it. What the game didn't track at all is left out instead, as a group.
internal static class PlayerStatGroupsMapper
{
    /// <summary>
    /// Under this many season minutes a per-90 figure says nothing (the game itself zeroes them below 72, and the
    /// distance below 90): the player gets his usage and no stat.
    /// </summary>
    public const int MinimumMinutes = 90;

    public static PlayerSeasonDetail? Read(BridgePlayerDto player, IReadOnlyCollection<PlayerStatGroup> requested)
    {
        return Read(path => Raw(player, path), requested, withUsage: false);
    }

    /// <summary>The same reading for a scouted player, whose numbers all come back as extra paths.</summary>
    public static PlayerSeasonDetail? Read(BridgeScoutedPlayerDto player, IReadOnlyCollection<PlayerStatGroup> requested, bool withUsage)
    {
        return Read(path => player.ExtraValues.TryGetValue(path, out var value) ? StatValueJsonConverter.ValueOf(value) : null, requested, withUsage);
    }

    // With no group asked for, withUsage still gives the player his usage: the minutes to cut by, the tracking flag.
    private static PlayerSeasonDetail? Read(Func<string, double?> raw, IReadOnlyCollection<PlayerStatGroup> requested, bool withUsage)
    {
        if ((requested.Count == 0 && !withUsage) || raw(GameConstants.Minutes) is not { } minutes)
        {
            return null;
        }

        var usage = new PlayerUsage
        {
            Appearances = raw(GameConstants.Appearances) is { } games ? (int)games : null,
            Minutes = (int)minutes,
            StartingAppearances = Whole(raw(PlayerStatConstants.StartingAppearances)),
            SubAppearances = Whole(raw(PlayerStatConstants.SubAppearances)),
            PlayerOfTheMatchAwards = Whole(raw(PlayerStatConstants.ManOfMatch)),
            // The game answers 0 for a player with no rated match.
            AverageRating = raw(PlayerStatConstants.OverallAverageRating) is > 0 and var rating ? rating : null,
            HeightCm = Whole(raw(PlayerStatConstants.Height))
        };
        var detail = new PlayerSeasonDetail { Usage = usage };

        if (minutes < MinimumMinutes)
        {
            return detail;
        }

        // The game tracks possession and running match by match; a player with neither has no detailed data at all.
        var distance = raw(PlayerStatConstants.DistanceRan);
        var tracked = distance > 0 || raw(PlayerStatConstants.PossessionLost) > 0;
        usage.Detailed = tracked;
        usage.DistanceKmPer90 = distance > 0 ? Per90(distance.Value, minutes) : null;

        foreach (var group in requested.Distinct().Where(PlayerStatConstants.Groups.ContainsKey))
        {
            if ((!tracked && PlayerStatConstants.TrackingDependent.Contains(group))
                || (group == PlayerStatGroup.Goalkeeping && !FacedShots(raw)))
            {
                continue;
            }

            var stats = new Dictionary<string, double>();

            foreach (var stat in PlayerStatConstants.Groups[group])
            {
                if (raw(stat.Path) is { } value)
                {
                    stats[stat.Name] = stat.PerNinety ? Per90(value, minutes) : value;
                }
            }

            AddFromTwoTotals(stats, group, raw, minutes);
            detail.Groups[group] = stats;
        }

        return detail;
    }

    // The two rates that need two totals: non-penalty xG plus xA, and the share of pressures that came off.
    private static void AddFromTwoTotals(Dictionary<string, double> stats, PlayerStatGroup group, Func<string, double?> raw, double minutes)
    {
        if (group == PlayerStatGroup.Shooting && raw(GameConstants.NonPenaltyExpectedGoals) is { } npxg && raw(GameConstants.ExpectedAssists) is { } xa)
        {
            stats[PlayerStatConstants.NonPenaltyExpectedGoalsPlusExpectedAssistsPer90] = Per90(npxg + xa, minutes);
        }

        // The shots as the game counted them: the rate does not always give the same total back.
        if (group == PlayerStatGroup.Shooting && raw(PlayerStatConstants.ShotAttempts) is { } attempts)
        {
            stats[PlayerStatKeys.Shooting.ShotAttempts] = attempts;
        }

        // No shot, no share: a 0 would rank him last among players who simply never shot.
        if (group == PlayerStatGroup.Shooting
            && raw(PlayerStatConstants.ShotAttempts) is > 0 and var shots
            && raw(GameConstants.ShotsOnTarget) is { } onTarget)
        {
            stats[PlayerStatConstants.ShotsOnTargetPercentage] = onTarget / shots * 100;
        }

        if (group == PlayerStatGroup.Passing
            && raw(PlayerStatConstants.PassAttempts) is > 0 and var passes
            && raw(PlayerStatConstants.PassCompleted) is { } passed)
        {
            stats[PlayerStatConstants.PassCompletionPercentage] = passed / passes * 100;
        }

        if (group == PlayerStatGroup.Pressing
            && raw(PlayerStatConstants.PressuresAttempted) is > 0 and var attempted
            && raw(PlayerStatConstants.PressuresCompleted) is { } completed)
        {
            stats[PlayerStatConstants.PressureSuccessPercentage] = completed / attempted * 100;
        }
    }

    // A goalkeeper is whoever has faced a shot this season; the others' goalkeeping numbers would all be zeroes.
    private static bool FacedShots(Func<string, double?> raw)
    {
        return raw(PlayerStatConstants.TotalSaves) > 0
            || raw(PlayerStatConstants.Conceded) > 0
            || raw(PlayerStatConstants.CleanSheets) > 0;
    }

    private static int? Whole(double? value)
    {
        return value is { } number ? (int)number : null;
    }

    private static double Per90(double total, double minutes)
    {
        return total / minutes * 90;
    }

    // The season's numbers the player has as properties of their own, and the rest, read as extra paths.
    private static double? Raw(BridgePlayerDto player, string path)
    {
        return path switch
        {
            GameConstants.Appearances => player.Appearances,
            GameConstants.Minutes => player.Minutes,
            GameConstants.Goals => player.Goals,
            GameConstants.Assists => player.Assists,
            GameConstants.ExpectedGoals => player.ExpectedGoals,
            GameConstants.NonPenaltyExpectedGoals => player.NonPenaltyExpectedGoals,
            GameConstants.ExpectedAssists => player.ExpectedAssists,
            GameConstants.ShotsPer90 => player.ShotsPer90,
            GameConstants.ShotsOnTarget => player.ShotsOnTarget,
            GameConstants.ChancesCreated => player.ChancesCreated,
            GameConstants.KeyPasses => player.KeyPasses,
            _ => player.ExtraPaths.TryGetValue(path, out var value) ? StatValueJsonConverter.ValueOf(value) : null
        };
    }
}
