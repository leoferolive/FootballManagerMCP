using System.Globalization;
using System.Text.Json;
using FootballManager.Domain.Matches;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Matches;

namespace FootballManager.Infrastructure.Mappings;

// Builds the match in progress from what the match screen answers: the match itself, its 46 match players (home side
// first) and each side's players' numbers. A team's numbers are summed from its players', because the game's own team
// totals don't move while a match is live.
/// <summary>The position and role in possession of a player of the user's who came on, from his own match player row (#143).</summary>
internal sealed record SubstituteRole(string Name, LiveMatchRole Role, int? CameOn);

internal static class LiveMatches
{
    internal const string NoMatch = "No match is in progress. Start a match (kick-off, or the match screen) and ask again.";

    internal const string NoScreen =
        "The game says a match is in progress, but its match screen isn't open, so there is nothing to read yet. "
        + "Ask again once the match is showing.";

    public static LiveMatch None(string message) => new() { InMatch = false, Message = message };

    /// <summary>Whether a row has no name: not answered, blank, or listed among the paths the game left pending.</summary>
    public static bool NameMissing(BridgeRecordDto<BridgeRowValues> row, string namePath)
    {
        return string.IsNullOrWhiteSpace(row.Values.Text(namePath))
            || row.Pending?.Any(path => path == namePath || path == LiveMatchConstants.OfPlayer(namePath)) == true
            || row.Errors?.Keys.Any(path => path == namePath || path == LiveMatchConstants.OfPlayer(namePath)) == true;
    }

    /// <param name="matchPlayers">All the match players' rows, home side first (empty when they weren't read).</param>
    /// <param name="homeStats">All of the home side's numbers rows in the game's order, and those of them with a name.</param>
    public static LiveMatch Build(
        BridgeLiveMatchDto match,
        IReadOnlyList<BridgeRecordDto<BridgeRowValues>> matchPlayers,
        (IReadOnlyList<BridgeRecordDto<BridgeRowValues>> All, IReadOnlyList<BridgeRecordDto<BridgeRowValues>> Kept) homeStats,
        (IReadOnlyList<BridgeRecordDto<BridgeRowValues>> All, IReadOnlyList<BridgeRecordDto<BridgeRowValues>> Kept) awayStats,
        List<string> warnings,
        IReadOnlyDictionary<(string Side, string Name, int Number), SeenPosition>? seen = null)
    {
        // The match players run home side first, as many as the home side's numbers list has (a competition may name
        // fewer than 12 substitutes, so it isn't always 23 each); if the lists don't add up to the players, half each.
        var homeCount = homeStats.All.Count;

        if (matchPlayers.Count > 0 && (homeStats.All.Count == 0 || homeCount + awayStats.All.Count != matchPlayers.Count))
        {
            homeCount = matchPlayers.Count / 2;

            if (homeStats.All.Count > 0 || awayStats.All.Count > 0)
            {
                warnings.Add(
                    $"The game's {matchPlayers.Count} match players and its {homeStats.All.Count} + {awayStats.All.Count} numbers rows don't add up, "
                    + "so the players are split in half and the numbers may not belong to the right players.");
            }
        }

        var homePlayers = Side("home", matchPlayers.Take(homeCount).ToList(), homeStats.All, warnings, seen);
        var awayPlayers = Side("away", matchPlayers.Skip(homeCount).ToList(), awayStats.All, warnings, seen);

        bool? humanIsHome = match.InvolvesHumanTeam == false ? null : match.IsHomeTeamHuman;
        var withPlayers = matchPlayers.Count > 0;
        var home = Team(match.HomeTeamName, humanIsHome == true, match.HomeLeaguePosition, homePlayers, homeStats.Kept, withPlayers);
        var away = Team(match.AwayTeamName, humanIsHome == false, match.AwayLeaguePosition, awayPlayers, awayStats.Kept, withPlayers);

        return new LiveMatch
        {
            InMatch = true,
            Period = match.Period,
            Clock = match.Clock,
            Minute = Minute(match.Clock),
            AddedTimeMinutes = match.AddedTime is > 0 ? match.AddedTime : null,
            HomeGoals = match.HomeScore,
            AwayGoals = match.AwayScore,
            HumanSide = humanIsHome is { } isHome ? (isHome ? Venue.Home : Venue.Away) : null,
            Opponent = match.Opponent ?? (humanIsHome switch { true => match.AwayTeamName, false => match.HomeTeamName, _ => null }),
            Competition = match.Competition,
            Stadium = match.Stadium,
            Attendance = match.Attendance,
            Kickoff = match.Kickoff,
            Weather = Weather(match.Weather),
            SubstitutionRules = Rules(match.Rules),
            Home = home,
            Away = away,
            Warnings = warnings
        };
    }

    /// <summary>
    /// Puts the player who holds each slot now in the tactic's lineup (#143). The game names a slot's player through the selection
    /// the tactic still has from before a substitution, so after one it names the player who LEFT, with a zero position and role
    /// (his mask is zeroed). The match players' list is right: it has the player on the pitch with the slot (team selection index) he
    /// holds. So, for the user's side, a slot whose name is a player who left (or isn't on the pitch) shows its occupant instead.
    /// Assumption (not yet checked live after a change of shape): the numbers rows' slot index and the tactic's TeamSelectionIndex
    /// are the same numbering (true in the 2028-08-12 captures, where the players run in slot order).
    /// A name that is of a player on the pitch in another slot is kept, with a warning (it contradicts the assumption). A slot nobody
    /// holds (a sent-off player not replaced) is left out; one with no occupant to tell (players not read, or no slot) is kept as
    /// the game said it, unless it names a player who is gone. For a replaced slot the game sent no position or role for, the
    /// position is the occupant's (in possession only, the out-of-possession one isn't known) and the role is missing, said in a warning.
    /// When the substitute's own row was read (<paramref name="substituteRoles"/>: the match players with the Tactic as reference), the
    /// in-possession position and role are his, and only the out-of-possession role is missing (no source of it yet), said in a warning.
    /// </summary>
    public static void AlignLineup(LiveMatch match, List<string> warnings, IReadOnlyList<SubstituteRole>? substituteRoles = null)
    {
        var tactic = match.Tactic;
        var side = match.HumanSide switch { Venue.Home => match.Home, Venue.Away => match.Away, _ => null };

        if (tactic is null || side is null || side.Players.Count == 0)
        {
            return;
        }

        var onPitch = side.Players.Where(player => player.Status == LivePlayerStatus.OnPitch).ToList();
        var holders = onPitch.Where(player => player.Slot is not null).ToLookup(player => player.Slot!.Value);
        var onPitchNames = onPitch.Select(player => player.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gone = side.Players
            .Where(player => player.Status is LivePlayerStatus.SubbedOff or LivePlayerStatus.SentOff)
            .Select(player => player.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lineup = new List<LiveMatchLineupSlot>();
        var withoutRole = new List<string>();
        var elsewhere = new List<string>();
        var midUpdate = new List<string>();
        var filled = new List<string>();

        static bool Blank(LiveMatchLineupSlot slot) => slot.InPossession is null && slot.OutOfPossession is null;

        // A slot with no position or role whose named player nobody replaced: the game's tactic already changed and the players
        // list hasn't yet (a read in the middle of a substitution, #143), so the name is probably of a player who is leaving.
        void Flag(LiveMatchLineupSlot slot)
        {
            if (Blank(slot))
            {
                slot.Uncertain = true;
                midUpdate.Add($"{slot.Slot} ({slot.Player})");
            }
        }

        foreach (var slot in tactic.Lineup)
        {
            var holder = holders[slot.Slot].Take(2).ToList() is [var only] ? only : null;
            var named = slot.Player;

            if (holder is null)
            {
                if (named is not null && gone.Contains(named))
                {
                    continue;
                }

                Flag(slot);
                lineup.Add(slot);
                continue;
            }

            if (string.Equals(named, holder.Name, StringComparison.OrdinalIgnoreCase))
            {
                Flag(slot);
                lineup.Add(slot);
                continue;
            }

            if (named is not null && onPitchNames.Contains(named))
            {
                elsewhere.Add($"{slot.Slot} ({named}, but {holder.Name} holds it)");
                lineup.Add(slot);
                continue;
            }

            slot.Player = holder.Name;

            if (Blank(slot) && SubstituteOf(substituteRoles, holder) is { } own)
            {
                // His own row's position is where he plays now; a role the game didn't name (or sent as false) is said missing as before.
                slot.InPossession = new LiveMatchRole { Position = own.Role.Position, Role = own.Role.Role };
                (own.Role.Role is null ? withoutRole : filled).Add($"{slot.Slot} ({holder.Name})");
            }
            else if (Blank(slot))
            {
                slot.InPossession = holder.Position is { } position ? new LiveMatchRole { Position = position } : null;
                withoutRole.Add($"{slot.Slot} ({holder.Name})");
            }

            lineup.Add(slot);
        }

        tactic.Lineup = lineup;

        if (withoutRole.Count > 0)
        {
            warnings.Add(
                $"The game sent no position or role for the lineup slot(s) {string.Join(", ", withoutRole)}, held by a substitute. "
                + "The player is the one on the pitch there now; the position shown is his in possession and the role is missing.");
        }

        if (filled.Count > 0)
        {
            warnings.Add(
                $"The lineup slot(s) {string.Join(", ", filled)} are held by a substitute: his position and role in possession are those "
                + "of his own match player (the slot's were zeroed by the game). His role out of possession can't be read yet and is missing.");
        }

        if (midUpdate.Count > 0)
        {
            warnings.Add(
                $"The game sent no position or role for the lineup slot(s) {string.Join(", ", midUpdate)} and no substitute holds them: "
                + "the tactic and the players list disagree, probably because a substitution is in progress. The player named may be leaving. "
                + "The data is mid-update: ask again.");
        }

        if (elsewhere.Count > 0)
        {
            warnings.Add(
                $"The game names, in the lineup slot(s) {string.Join(", ", elsewhere)}, a player who is on the pitch in another slot, "
                + "so the slot's player was not changed; the lineup may not be reliable there.");
        }
    }

    // The substitute's own row when it is one: he came on and a single row of the user's has his name (one of them is picked by
    // the slot he holds already, so the name only has to be told from the others'), and, if the minutes are known on both sides, he came on then.
    private static SubstituteRole? SubstituteOf(IReadOnlyList<SubstituteRole>? roles, LiveMatchPlayer holder)
    {
        var same = roles?.Where(role => string.Equals(role.Name, holder.Name, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();

        return same is [var only] && (only.CameOn is null || holder.MinuteOn is null || only.CameOn == holder.MinuteOn) ? only : null;
    }

    /// <summary>The whole minutes of a "mm:ss" clock.</summary>
    public static int? Minute(string? clock)
    {
        var minutes = clock?.Split(':')[0];
        return int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static LiveMatchTeam Team(
        string? name, bool isHuman, string? leaguePosition, List<LiveMatchPlayer> players,
        IReadOnlyList<BridgeRecordDto<BridgeRowValues>> stats, bool withPlayers)
    {
        return new LiveMatchTeam
        {
            Name = name ?? string.Empty,
            IsHuman = isHuman,
            LeaguePosition = leaguePosition,
            // Without the match players read, the cards are those the numbers rows carry.
            YellowCards = withPlayers ? players.Count(player => player.YellowCard) : stats.Count(row => row.Values.Flag(LiveMatchConstants.Yellow)),
            RedCards = withPlayers ? players.Count(player => player.RedCard) : stats.Count(row => row.Values.Flag(LiveMatchConstants.Red)),
            Stats = Sum(stats.Select(row => Stats(row.Values))),
            Players = players
        };
    }

    // A side's players: each match player with his numbers, ordered as the pitch reads: the eleven by slot, then the bench,
    // then those who left. The two lists run in the same order (seen live: the numbers' row i is the side's player i), so a
    // player's numbers are the row at his place when its name and squad number agree with his; failing that, the row with
    // his name and number, then the only one left with his number (squad numbers may repeat, or be 0, so number alone is
    // the last resort). A player no row answers for is shown without numbers, and the answer says so.
    private static List<LiveMatchPlayer> Side(
        string side, IReadOnlyList<BridgeRecordDto<BridgeRowValues>> rows, IReadOnlyList<BridgeRecordDto<BridgeRowValues>> stats,
        List<string> warnings, IReadOnlyDictionary<(string Side, string Name, int Number), SeenPosition>? seen)
    {
        var taken = new HashSet<int>();
        var entries = new List<(LiveMatchPlayer Player, int Slot)>();
        var unmatched = new List<string>();

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];

            if (NameMissing(row, LiveMatchConstants.PlayerName))
            {
                continue;
            }

            var found = Find(row.Values, index, stats, taken);

            if (found is { } at)
            {
                taken.Add(at);
            }
            else if (stats.Count > 0)
            {
                unmatched.Add(row.Values.Text(LiveMatchConstants.PlayerName)!);
            }

            var entry = Player(row.Values, found is { } hit ? stats[hit].Values : null);

            entries.Add(entry);
        }

        // One who left should keep his slot's position, but the user's side zeroes the mask of a player substituted off (live
        // capture, #142), while the AI's keeps it. Where it is gone it is deduced from the slot he held (DeduceFromSlot); one
        // that can't be deduced, or a sent-off one without it (with his numbers row found), is said in a warning.
        var noPosition = DeduceFromSlot(entries, side, seen);

        if (noPosition.Count > 0)
        {
            warnings.Add(
                $"Position not sent by the game for {string.Join(", ", noPosition)} ({side} side), who left the pitch, "
                + "and it could not be deduced from the slot (marked uncertain or left out).");
        }

        if (unmatched.Count > 0)
        {
            warnings.Add(
                $"No numbers row of the {side} side matched {string.Join(", ", unmatched)} (by place, name or squad number), "
                + "so they are shown without numbers.");
        }

        return entries
            .OrderBy(entry => entry.Player.Status)
            .ThenBy(entry => entry.Player.Status == LivePlayerStatus.OnPitch ? entry.Slot : 0)
            .ThenBy(entry => entry.Player.Status is LivePlayerStatus.SubbedOff or LivePlayerStatus.SentOff ? entry.Player.MinuteOff ?? 0 : 0)
            .Select(entry => entry.Player)
            .ToList();
    }

    // The user's side: the game zeroes the position mask of a player substituted off (his PlayerTeamSelectionIndex is -1 too),
    // and the substitute inherits the slot. So his last position is the position the slot has now: that of the substitute who
    // came on at the minute he went off. This is only a deduction: a substitute whose position changed afterwards (a tactical
    // change, a swap with a team-mate) gives a wrong answer; it is marked PositionFrom = slotOfSubstitute for that reason.
    // When the slot can't be told (more than one change in that minute, or the substitute is gone, has no slot or no position)
    // nothing is guessed: the position stays empty and is marked uncertain. Returns the names of those left without a
    // position (substituted off ones are included only when they were found with their numbers row).
    //
    // The primary source (#143) is the position he was last seen in on the pitch (LiveMatchPositionMemory): the slot's position
    // now is not his (the substitute may have gone to another role, or the shape changed with the change). The pairing by minute
    // below is only the fallback for a player never seen, so it is as unsafe as it says.
    private static List<string> DeduceFromSlot(
        List<(LiveMatchPlayer Player, int Slot)> entries, string side, IReadOnlyDictionary<(string Side, string Name, int Number), SeenPosition>? seen)
    {
        var left = new List<string>();

        foreach (var (player, _) in entries)
        {
            var gone = player.Status is LivePlayerStatus.SubbedOff or LivePlayerStatus.SentOff;

            if (!gone || player.Position is not null || player.Stats is null)
            {
                continue;
            }

            if (seen?.GetValueOrDefault((side, player.Name, player.SquadNumber)) is { } last)
            {
                player.Position = last.Position;
                player.PositionFrom = PositionSources.LastSeen;
                player.PositionSeenMinute = last.Minute;
                continue;
            }

            if (player.Status == LivePlayerStatus.SubbedOff && player.MinuteOff is { } minute)
            {
                var leavers = entries.Count(other => other.Player.MinuteOff == minute
                    && other.Player.Status is LivePlayerStatus.SubbedOff or LivePlayerStatus.SentOff);
                var entrants = entries.Where(other => other.Player.MinuteOn == minute).ToList();

                if (leavers == 1 && entrants.Count == 1
                    && entrants[0] is { Slot: not int.MaxValue, Player: { Status: LivePlayerStatus.OnPitch, Position: { } position } })
                {
                    player.Position = position;
                    player.PositionFrom = PositionSources.SlotOfSubstitute;
                    continue;
                }

                player.PositionFrom = PositionSources.Uncertain;
            }

            left.Add(player.Name);
        }

        return left;
    }

    // The numbers row of the player at a place: see Side. Null when none answers for him.
    // Checked for #142 (a player who left, seen without a position): a substitution doesn't move rows. In the 55' capture the
    // numbers lists keep the same order as at half time (bench players stay at their place with slot -1, the leaver keeps his
    // row and mask), so the match by place agrees for him, and a wrong row can't be told apart by name or number (squad numbers
    // repeat only across sides, names are compared too). So no pairing bug was found. Settled by the live capture at 82' (#142):
    // the user's side zeroes the mask of a player substituted off, the AI's keeps it (see DeduceFromSlot).
    private static int? Find(BridgeRowValues player, int place, IReadOnlyList<BridgeRecordDto<BridgeRowValues>> stats, HashSet<int> taken)
    {
        var name = player.Text(LiveMatchConstants.PlayerName);
        var number = player.Int(LiveMatchConstants.SquadNumber);

        bool Agrees(int at, bool needName)
        {
            if (at < 0 || at >= stats.Count || taken.Contains(at))
            {
                return false;
            }

            // A row the game left empty (a failed read) says nothing, so it can't stand for a player.
            if (stats[at].Values.IsEmpty || NameMissing(stats[at], LiveMatchConstants.StatsName))
            {
                return false;
            }

            var row = stats[at].Values;
            var rowName = row.Text(LiveMatchConstants.StatsName);
            var rowNumber = row.Int(LiveMatchConstants.SquadNumber);

            // A name or a number the game left out of a row can't contradict; a name must be there to be the proof, though.
            var nameOk = rowName is null || name is null
                ? !needName
                : string.Equals(rowName.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase);
            var numberOk = rowNumber is null || number is null || rowNumber == number;

            return nameOk && numberOk;
        }

        if (Agrees(place, needName: false))
        {
            return place;
        }

        for (var at = 0; at < stats.Count; at++)
        {
            if (Agrees(at, needName: true))
            {
                return at;
            }
        }

        if (number is { } wanted)
        {
            var same = Enumerable.Range(0, stats.Count)
                .Where(at => !taken.Contains(at) && stats[at].Values.Int(LiveMatchConstants.SquadNumber) == wanted)
                .ToList();

            return same.Count == 1 ? same[0] : null;
        }

        return null;
    }

    private static (LiveMatchPlayer Player, int Slot) Player(BridgeRowValues row, BridgeRowValues? stats)
    {
        var number = row.Int(LiveMatchConstants.SquadNumber) ?? 0;

        var red = row.Flag(LiveMatchConstants.Red);
        var cameOff = row.Int(LiveMatchConstants.CameOffMinute) is > 0 and var off ? off : (int?)null;
        var cameOn = row.Int(LiveMatchConstants.CameOnMinute) is > 0 and var on ? on : (int?)null;

        // Seen live: a substitute who has come on is no longer "IsSub", and one who left keeps his slot's position.
        var status = red ? LivePlayerStatus.SentOff
            : cameOff is not null ? LivePlayerStatus.SubbedOff
            : row.Flag(LiveMatchConstants.IsSub) ? LivePlayerStatus.Bench
            : LivePlayerStatus.OnPitch;

        var mask = stats?.Number(LiveMatchConstants.StatsPosition) is { } bits and > 0 ? (ulong)bits : 0UL;
        var rating = row.Number(LiveMatchConstants.Rating) is > 0 and var value ? value : (double?)null;

        var player = new LiveMatchPlayer
        {
            Name = row.Text(LiveMatchConstants.PlayerName)!,
            SquadNumber = number,
            Status = status,
            Position = status == LivePlayerStatus.Bench || mask == 0 ? null : PositionMasks.ToPosition(mask),
            IsCaptain = row.Flag(LiveMatchConstants.IsCaptain),
            Condition = row.Int(LiveMatchConstants.Condition),
            Sharpness = row.Int(LiveMatchConstants.Sharpness),
            Rating = rating,
            Goals = row.Int(LiveMatchConstants.Goals) ?? stats?.Int(LiveMatchConstants.Goals) ?? 0,
            Assists = row.Int(LiveMatchConstants.Assists) ?? stats?.Int(LiveMatchConstants.Assists) ?? 0,
            YellowCard = row.Flag(LiveMatchConstants.Yellow),
            RedCard = red,
            MinuteOn = cameOn,
            MinuteOff = cameOff,
            Stats = status == LivePlayerStatus.Bench || stats is null ? null : Stats(stats)
        };

        var heldSlot = stats?.Int(LiveMatchConstants.SlotIndex) is >= 0 and var slot ? slot : (int?)null;

        if (status == LivePlayerStatus.OnPitch)
        {
            player.Slot = heldSlot;
        }

        return (player, heldSlot ?? int.MaxValue);
    }

    private static LiveMatchStats Stats(BridgeRowValues row)
    {
        var attempted = row.Int(LiveMatchConstants.PassAttempts) ?? 0;
        var completed = row.Int(LiveMatchConstants.PassCompleted) ?? 0;

        return new LiveMatchStats
        {
            Shots = row.Int(LiveMatchConstants.Shots) ?? 0,
            ShotsOnTarget = row.Int(LiveMatchConstants.ShotsOnTarget) ?? 0,
            ExpectedGoals = row.Number(LiveMatchConstants.ExpectedGoals) ?? 0,
            PassesAttempted = attempted,
            PassesCompleted = completed,
            PassCompletionPercent = Percent(completed, attempted),
            KeyPasses = row.Int(LiveMatchConstants.KeyPasses) ?? 0,
            FoulsCommitted = row.Int(LiveMatchConstants.FoulsMade) ?? 0,
            FoulsSuffered = row.Int(LiveMatchConstants.FoulsAgainst) ?? 0,
            TacklesAttempted = row.Int(LiveMatchConstants.TackleAttempts) ?? 0,
            TacklesCompleted = row.Int(LiveMatchConstants.TackleCompleted) ?? 0,
            Interceptions = row.Int(LiveMatchConstants.Interceptions) ?? 0,
            PossessionWon = row.Int(LiveMatchConstants.PossessionWon) ?? 0,
            PossessionLost = row.Int(LiveMatchConstants.PossessionLost) ?? 0,
            Corners = row.Int(LiveMatchConstants.Corners) ?? 0,
            Saves = row.Int(LiveMatchConstants.TotalSaves) ?? 0,
            DistanceKm = row.Number(LiveMatchConstants.DistanceRan) ?? 0
        };
    }

    private static LiveMatchStats Sum(IEnumerable<LiveMatchStats> all)
    {
        var total = new LiveMatchStats();

        foreach (var stats in all)
        {
            total.Shots += stats.Shots;
            total.ShotsOnTarget += stats.ShotsOnTarget;
            total.ExpectedGoals += stats.ExpectedGoals;
            total.PassesAttempted += stats.PassesAttempted;
            total.PassesCompleted += stats.PassesCompleted;
            total.KeyPasses += stats.KeyPasses;
            total.FoulsCommitted += stats.FoulsCommitted;
            total.FoulsSuffered += stats.FoulsSuffered;
            total.TacklesAttempted += stats.TacklesAttempted;
            total.TacklesCompleted += stats.TacklesCompleted;
            total.Interceptions += stats.Interceptions;
            total.PossessionWon += stats.PossessionWon;
            total.PossessionLost += stats.PossessionLost;
            total.Corners += stats.Corners;
            total.Saves += stats.Saves;
            total.DistanceKm += stats.DistanceKm;
        }

        total.PassCompletionPercent = Percent(total.PassesCompleted, total.PassesAttempted);
        return total;
    }

    private static int? Percent(int part, int whole)
    {
        return whole > 0 ? (int)Math.Round(100.0 * part / whole, MidpointRounding.AwayFromZero) : null;
    }

    private static string? Weather(BridgeWeatherDto? weather)
    {
        var parts = new[] { weather?.WeatherDescriptionString, weather?.WeatherWindDescriptionString }
            .Where(part => !string.IsNullOrWhiteSpace(part));

        var text = string.Join(", ", parts);
        return text.Length == 0 ? null : text;
    }

    // The rules as the game words them: one text, or a list of texts.
    private static string? Rules(JsonElement? rules)
    {
        var text = rules switch
        {
            { ValueKind: JsonValueKind.String } value => value.GetString(),
            { ValueKind: JsonValueKind.Array } value => string.Join(
                " ", value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString())),
            _ => null
        };

        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
