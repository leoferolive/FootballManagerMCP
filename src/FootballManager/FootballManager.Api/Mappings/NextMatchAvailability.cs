using FootballManager.Api.Responses.Players;
using FootballManager.Domain.Players;

namespace FootballManager.Api.Mappings;

/// <summary>
/// Reads "can he play the next match?" off a player's status icons, by the exact key names of the game's
/// FM.UI.PlayerStatusFlag enum (captured live on FM 27.2.0: 178 values). There is no suspension flag in that enum:
/// a suspension can only show through a status row's IneligibilityReason (non-zero), which has not been seen live yet.
/// Keys the enum does not have (a newer game) leave availability unknown.
/// </summary>
public static class NextMatchAvailability
{
    // Below this match sharpness (%) the player is flagged (assumed threshold, not a game rule).
    public const int LowSharpness = 60;

    public const string SuspensionNote = "suspension not readable yet";

    // Blocking flags -> stable reason key. "International" (43) is assumed to mean called up for international duty
    // (SeniorInternational, 62, looks like a category and is harmless); not yet confirmed live.
    private static readonly Dictionary<string, string> Blocking = new(StringComparer.OrdinalIgnoreCase)
    {
        ["InjuredNotInTraining"] = "Injured",
        ["HasDoesNotTrainInjury"] = "Injured",
        ["International"] = "InternationalDuty",
        ["CupTied"] = "Ineligible",
        ["UnregisteredWithRestrictedRule"] = "NotRegistered",
        ["RegisteredForDifferentTeam"] = "NotRegistered",
        ["NoWorkPermit"] = "Ineligible",
        ["OnLoanTo"] = "OnLoan"
    };

    // Flags that never stop him playing but are worth knowing.
    private static readonly Dictionary<string, string> Warning = new(StringComparer.OrdinalIgnoreCase)
    {
        ["InjuredInLightTraining"] = "InjuredInLightTraining",
        ["Tired"] = "Tired",
        ["Jaded"] = "Jaded",
        ["LacksMatchFitness"] = "LacksMatchFitness",
        ["NeedsARest"] = "NeedsRest",
        ["OnAYellowCard"] = "OnAYellowCard",
        ["FitnessTestResult"] = "FitnessTest",
        ["Play45Mins"] = "Play45Mins",
        ["SlightConcern"] = "SlightConcern",
        ["ReceivingInjections"] = "ReceivingInjections",
        ["IsBeingRested"] = "IsBeingRested"
    };

    // The rest of the real enum: transfers, contracts, reactions, registration categories, in-match events, ... none decides a match.
    private static readonly HashSet<string> Harmless = new(StringComparer.OrdinalIgnoreCase)
    {
        "Invalid", "Virtual", "FansFavourite", "Unhappy", "TransferListed", "ListedByRequest", "ListedForLoan", "OnLoanFrom",
        "OnLoanFromButCanBeSelected", "Wanted", "SubjectToABid", "FutureTransfer", "Scouted", "Analysed", "OutOfContract",
        "AmateurContract", "PlayerRetiring", "PlayerRetired", "LeavingEndOfContract", "WantsReassurance", "Withdrawn",
        "FromHumanClub", "OnTrialAt", "OnTrialAway", "IsOnHumanShortlist", "YouthContract", "SubjectToAnEnquiry", "Drafted",
        "AvailableForReserveTeam", "NotMadeAvailableForReserveTeam", "SeniorInternational", "InternationalGoodPlayerReaction",
        "InternationalPoorPlayerReaction", "InternationalGeneralPlayerReaction", "Foreign", "ForeignNonAsian", "NonEec",
        "NonEecU18", "NonEecSignedFromAbroad", "FreeAgent", "UnwantedListed", "DevelopmentListed", "PlayerWaitingOnPromiseForHappiness",
        "PlayerSupportingUnhappyTeamMate", "PlayerAgainstUnhappyTeamMate", "PlayerAgainstManagerBackingDown",
        "PlayerSupportingUnhappyTeamMatePromise", "PlayerHasActivePromiseTarget", "AskingToLeave", "UnresolveableUnhappy",
        "ExploreOptionsEndOfContract", "ChallengeGoldenGeneration", "GoodPlayerReactionToPressConference",
        "PoorPlayerReactionToPressConference", "GoodPlayerReactionToChat", "PoorPlayerReactionToChat",
        "GoodPlayerReactionToBonus", "PoorPlayerReactionToBonus", "PersonIsOnLanguageCourse", "StudyingForACoachingBadge",
        "PersonIsOnALeadershipTrainingCourse", "NonPlayerRetiring", "NonPlayerRetired", "SubjectToABidInvolvingHumanClub",
        "TwoYellows", "RedCard", "MajorInjury", "MinorInjury", "YellowCard", "ManOfTheMatch", "SubOff", "SubOnOff", "SubOn",
        "InjuredOff", "TakenOff", "SubOnInjuredOff", "SubOnTakenOff", "MaxWageExempt", "WorkPermitExempt", "YouthWorkPermit",
        "HasEscWorkPermit", "PostBrexitSettledStatus", "QualifyingPlayer", "NotCommitedToRepresentNation", "ScholarshipPlayer",
        "ClubIconPlayer", "MarqueePlayer", "GuestPlayer", "MatureAgeRookiePlayer", "FirstYearSeniorPlayer",
        "ChineseNaturalisedPlayer", "NationBornPlayer", "NonNationBornPlayer", "ExtraNonEuPlayerThatCanTBeRegistered",
        "AffiliateControlsContractRenewal", "BClubManagerControlsPlayerSale", "SameNationHomegrownPlayerFromClub4Years1221",
        "NonSaudiBornU26ForeignPlayer", "NonSaudiBornForeignPlayer"
    };

    public static NextMatchResponse Of(Player player)
    {
        var reasons = new List<NextMatchReasonResponse>();
        var warnings = new List<NextMatchReasonResponse>();
        var unknown = new List<string>();

        foreach (var status in player.Statuses)
        {
            var key = status.Key;

            if (status.IneligibilityReason is > 0)
            {
                // Unverified: how a suspension would show, if the game expresses it here.
                Add(reasons, "Ineligible", status.Label, $"IneligibilityReason {status.IneligibilityReason}" + (status.Detail != null ? $": {status.Detail}" : ""));
            }

            if (key == null)
            {
                unknown.Add(status.Label ?? "?");
            }
            else if (Blocking.TryGetValue(key, out var reason))
            {
                Add(reasons, reason, status.Label, status.Detail);
            }
            else if (Warning.TryGetValue(key, out var warning))
            {
                Add(warnings, warning, status.Label, status.Detail);
            }
            else if (!Harmless.Contains(key) && !IsRegistrationCategory(key))
            {
                unknown.Add(key);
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

        bool? available = reasons.Count > 0 ? false : unknown.Count > 0 ? null : true;

        return new NextMatchResponse
        {
            Available = available,
            Reasons = reasons.Count > 0 ? reasons : null,
            Warnings = warnings.Count > 0 ? warnings : null,
            Note = available switch
            {
                null => "Status keys not in the known FM 27.2.0 list: " + string.Join(", ", unknown.Distinct()),
                true => SuspensionNote,
                _ => null
            }
        };
    }

    // DoesntNeedRegistered, IsU21, IsO35, Homegrown..., Mls..., Nwsl...: registration categories, not blockers.
    private static bool IsRegistrationCategory(string key)
    {
        return key.EndsWith("DoesntNeedRegistered", StringComparison.Ordinal)
               || key.StartsWith("Homegrown", StringComparison.Ordinal)
               || key.StartsWith("Mls", StringComparison.Ordinal)
               || key.StartsWith("Nwsl", StringComparison.Ordinal)
               || key.StartsWith("Eu", StringComparison.Ordinal)
               || System.Text.RegularExpressions.Regex.IsMatch(key, "^Is(U|O|DomesticO)\\d+$");
    }

    private static void Add(List<NextMatchReasonResponse> list, string key, string? label, string? detail)
    {
        if (list.All(r => r.Key != key))
        {
            list.Add(new NextMatchReasonResponse { Key = key, Label = label, Detail = detail });
        }
    }
}
