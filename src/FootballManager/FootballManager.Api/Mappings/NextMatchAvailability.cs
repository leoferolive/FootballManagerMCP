using FootballManager.Api.Responses.Players;
using FootballManager.Domain.Players;

namespace FootballManager.Api.Mappings;

/// <summary>
/// Reads "can he play the next match?" off a player's status icons. Status keys are the game's English names for
/// FM.UI.PlayerStatusFlag, matched by words because the full enum was never captured offline. Only Injured (and the
/// IsInjured field) is confirmed live; Banned/Suspended, not-registered, ineligible and international-duty keys are
/// ASSUMED names and must be confirmed in the game (issue #211).
/// </summary>
public static class NextMatchAvailability
{
    // Below this match sharpness (%) the player is flagged (assumed threshold, not a game rule).
    public const int LowSharpness = 60;

    private static readonly (string Key, string[] Words)[] Blocking =
    [
        ("Injured", ["injur"]),
        ("Suspended", ["banned", "suspen"]),
        ("NotRegistered", ["unregister", "notregister", "notinsquad", "nocompetitionregistration"]),
        ("Ineligible", ["ineligible", "noteligible", "cuptied"]),
        ("InternationalDuty", ["international", "nationalteam", "nationalduty"]),
        ("OnLoan", ["loanedout", "onloan"])
    ];

    // Statuses seen live (or obviously harmless) that never decide a match: anything else is "unknown".
    private static readonly string[] Harmless =
    [
        "transfer", "promise", "wanted", "reserve", "press", "talk", "language", "happiness", "morale", "trial",
        "contract", "scout", "watch", "loanlisted", "listed", "captain", "interest", "offer", "rejected", "unhappy",
        "invalid", "substitut", "enter"
    ];

    public static NextMatchResponse Of(Player player)
    {
        var reasons = new List<NextMatchReasonResponse>();
        var warnings = new List<NextMatchReasonResponse>();
        var unknown = new List<string>();

        foreach (var status in player.Statuses)
        {
            var key = status.Key ?? "";
            var lower = key.ToLowerInvariant();

            var blocking = Array.Find(Blocking, b => lower.Length > 0 && b.Words.Any(lower.Contains));

            if (blocking.Key != null)
            {
                Add(reasons, blocking.Key, status.Label, status.Detail);
            }
            else if (lower.Contains("fitness"))
            {
                Add(warnings, "FitnessTest", status.Label, status.Detail);
            }
            else if (lower.Contains("rest") && !lower.Contains("interest") && !lower.Contains("restrict"))
            {
                Add(warnings, "NeedsRest", status.Label, status.Detail);
            }
            else if (lower.Length == 0 || !Harmless.Any(lower.Contains))
            {
                unknown.Add(key.Length > 0 ? key : status.Label ?? "?");
            }
        }

        if (player.IsInjured && reasons.All(r => r.Key != "Injured"))
        {
            Add(reasons, "Injured", "Injured", null);
        }

        if (player.LoanClub != null && reasons.All(r => r.Key != "OnLoan"))
        {
            Add(reasons, "OnLoan", "On loan", player.LoanClub);
        }

        if (player.MatchSharpness is < LowSharpness)
        {
            Add(warnings, "LowMatchSharpness", "Low match sharpness", $"{player.MatchSharpness}%");
        }

        return new NextMatchResponse
        {
            Available = reasons.Count > 0 ? false : unknown.Count > 0 ? null : true,
            Reasons = reasons.Count > 0 ? reasons : null,
            Warnings = warnings.Count > 0 ? warnings : null,
            Note = reasons.Count == 0 && unknown.Count > 0
                ? "Unclassified status keys (could be a suspension, registration or eligibility flag): " + string.Join(", ", unknown.Distinct())
                : null
        };
    }

    private static void Add(List<NextMatchReasonResponse> list, string key, string? label, string? detail)
    {
        if (list.All(r => r.Key != key))
        {
            list.Add(new NextMatchReasonResponse { Key = key, Label = label, Detail = detail });
        }
    }
}
