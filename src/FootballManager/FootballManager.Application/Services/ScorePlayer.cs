using FootballManager.Domain.Players;
using FootballManager.Domain.Scouting;

namespace FootballManager.Application.Services;

/// <summary>A player of any source (a league's squads, the user's squad, a scouting list) as the scores and tables read him.</summary>
internal sealed record ScorePlayer(
    PeerPlayer Peer,
    IReadOnlyList<PlayerAttribute> Attributes,
    double? Rating = null,
    string? Nation = null,
    string? Positions = null,
    string? WageText = null,
    decimal? WageRaw = null,
    int? Grade = null,
    string? GradeLabel = null,
    string? ValueText = null,
    string? BestPosition = null,
    string? BestRole = null)
{
    public int Id => Peer.Id;
    public string Name => Peer.Name;
    public int? Age => Peer.Age;
    public string? Club => string.IsNullOrEmpty(Peer.TeamName) ? null : Peer.TeamName;
    public int Minutes => Peer.Minutes;

    /// <summary>A player of a league's squads read for the percentiles.</summary>
    public static ScorePlayer From(PeerPlayer peer)
    {
        return new ScorePlayer(
            peer, [], Positive(peer.AverageRating ?? peer.Detail?.Usage.AverageRating), WageText: peer.Contract?.Wage?.Display, WageRaw: peer.Contract?.Wage?.Amount,
            ValueText: peer.Contract?.Value);
    }

    /// <summary>A player of the user's squad.</summary>
    public static ScorePlayer From(Player player, int teamId, string club)
    {
        var peer = new PeerPlayer(
            player.Id, player.Name, teamId, club, PositionGroups.Of(player), PositionGroups.Default(player),
            player.StatGroups?.Usage.Minutes ?? 0, player.StatGroups, player.Age, player.Contract, player.ClubWageUnanswered,
            player.AverageRating is > 0 ? player.AverageRating : null);

        return new ScorePlayer(
            peer, player.Attributes, Positive(peer.AverageRating ?? peer.Detail?.Usage.AverageRating), Positions: player.Positions, WageText: player.Contract?.Wage?.Display,
            WageRaw: player.Contract?.Wage?.Amount, ValueText: player.Contract?.Value, BestRole: player.BestRole);
    }

    /// <summary>A player of a scouting list: no team context, and the position group the scouts rate him best in.</summary>
    public static ScorePlayer From(ScoutedPlayer player)
    {
        var groups = player.BestPosition is { } best ? new List<PositionGroup> { PositionGroups.Of(best.Position) } : [];
        var peer = new PeerPlayer(
            player.Id, player.Name, -1, player.Club ?? string.Empty, groups, groups.Count > 0 ? groups[0] : null,
            player.StatGroups?.Usage.Minutes ?? 0, player.StatGroups, player.Age, player.Contract, player.ClubWageUnanswered);

        return new ScorePlayer(
            peer, player.Attributes, Positive(player.StatGroups?.Usage.AverageRating), Nation: player.Nation, Positions: player.Positions,
            WageText: player.Wage, WageRaw: player.MinWage?.Amount,
            Grade: player.Grade, GradeLabel: player.GradeLabel, ValueText: player.Value,
            BestPosition: player.BestPosition is { } position ? position.Code : null, BestRole: player.BestRole);
    }

    private static double? Positive(double? rating)
    {
        return rating is > 0 ? rating : null;
    }

    /// <summary>
    /// An attribute's value: 1-20 when exact, the middle of the range while scouting is incomplete (estimated), null when the
    /// game masks it or the player has none read.
    /// </summary>
    public (double Value, bool Estimated)? Attribute(string name)
    {
        var attribute = Attributes.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        return attribute is { IsKnown: true }
            ? ((attribute.Min!.Value + attribute.Max!.Value) / 2.0, attribute.Min != attribute.Max)
            : null;
    }
}
