using System.Text.Json;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Serialization;

namespace FootballManager.Infrastructure.Mappings;

// Turns the stat paths a player came back with into the groups they belong to. A group is there when its paths were
// asked for; inside it, a stat the game answers 0 for is left out, since the game can't tell a player who never did
// a thing from a league it doesn't keep that number for, and a 0 reads as a measurement either way.
internal static class PlayerStatGroupsMapper
{
    public static Dictionary<PlayerStatGroup, Dictionary<string, double>>? Read(BridgePlayerDto player)
    {
        // A player without minutes has nothing to divide by: every per-90 figure the game gives him is 0.
        if (player.Minutes is not > 0)
        {
            return null;
        }

        var groups = new Dictionary<PlayerStatGroup, Dictionary<string, double>>();
        var asked = false;

        foreach (var (group, paths) in PlayerStatConstants.Groups)
        {
            // Asked for when any of its extra paths came back: the typed ones are also there for the season's numbers.
            if (!paths.Any(player.AttributeBounds.ContainsKey))
            {
                continue;
            }

            asked = true;
            var stats = new Dictionary<string, double>();

            foreach (var path in paths)
            {
                Add(stats, Name(path), Raw(player, path));
            }

            AddWorkedOut(stats, group, player);

            if (stats.Count > 0)
            {
                groups[group] = stats;
            }
        }

        // Minutes with nothing else is an answer too: the game kept no numbers for a player who did play.
        if (!asked)
        {
            return null;
        }

        var usage = new Dictionary<string, double>();
        Add(usage, GameConstants.Appearances, player.Appearances);
        Add(usage, GameConstants.Minutes, player.Minutes);
        groups[PlayerStatGroup.Usage] = usage;

        return groups;
    }

    // The rates the game doesn't give right: per 90 from totals, and a share between two counts.
    private static void AddWorkedOut(Dictionary<string, double> stats, PlayerStatGroup group, BridgePlayerDto player)
    {
        var minutes = player.Minutes!.Value;

        switch (group)
        {
            case PlayerStatGroup.Shooting:
                Add(stats, PlayerStatConstants.NonPenaltyExpectedGoalsPer90, Per90(player.NonPenaltyExpectedGoals, minutes));
                Add(stats, PlayerStatConstants.NonPenaltyExpectedGoalsPlusExpectedAssistsPer90,
                    Per90(player.NonPenaltyExpectedGoals + player.ExpectedAssists, minutes));
                break;
            case PlayerStatGroup.Creating:
                Add(stats, PlayerStatConstants.ExpectedAssistsPer90, Per90(player.ExpectedAssists, minutes));
                Add(stats, PlayerStatConstants.FoulsAgainstPer90, Per90(Raw(player, PlayerStatConstants.FoulsAgainst), minutes));
                break;
            case PlayerStatGroup.Defending:
                Add(stats, PlayerStatConstants.FoulsPer90, Per90(Raw(player, PlayerStatConstants.FoulsMade), minutes));
                break;
            case PlayerStatGroup.Pressing:
                var attempted = Raw(player, "PressuresAttemptedPer90");
                var completed = Raw(player, "PressuresCompletedPer90");
                Add(stats, PlayerStatConstants.PressureSuccessPercentage,
                    attempted > 0 && completed is not null ? completed / attempted * 100 : null);
                break;
            case PlayerStatGroup.Goalkeeping:
                Add(stats, PlayerStatConstants.SavesPer90, Per90(Raw(player, PlayerStatConstants.TotalSaves), minutes));
                break;
        }
    }

    private static double? Per90(double? total, double minutes)
    {
        return total is null ? null : total / minutes * 90;
    }

    private static void Add(Dictionary<string, double> stats, string name, double? value)
    {
        if (value is { } number && number != 0)
        {
            stats[name] = number;
        }
    }

    // Shots per 90 is read with the season's numbers (a typed property); the rest are extra paths.
    private static double? Raw(BridgePlayerDto player, string path)
    {
        return path == GameConstants.ShotsPer90
            ? player.ShotsPer90
            : player.AttributeBounds.TryGetValue(path, out var value) ? StatValueJsonConverter.ValueOf(value) : null;
    }

    // The stat's name in the answer: the game's, but for the one it words as a total ("TotalExpectedSavePercentage"
    // is the save percentage the shots faced were worth) and the saves total, kept under the rate it's turned into.
    private static string Name(string path)
    {
        return path switch
        {
            PlayerStatConstants.TotalExpectedSavePercentage => "ExpectedSavePercentage",
            PlayerStatConstants.TotalSaves => "Saves",
            PlayerStatConstants.TotalSavePercentage => "SavePercentage",
            _ => path
        };
    }
}
