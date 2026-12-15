using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Dtos.Players;

namespace FootballManager.Infrastructure.Mappings;

// A player's Medical Centre figures as the domain's. The game always sends an injury record; only an active one is a
// real injury. Its texts are the game's, in its language, and are passed through untouched.
internal static class FitnessMapping
{
    public static PlayerFitness Player(BridgeFitnessDto player)
    {
        var injury = player.CurrentInjury;

        return new PlayerFitness
        {
            PlayerId = player.Id,
            Name = player.Name,
            Condition = player.Condition,
            ConditionLabel = Text(player.ConditionLabel),
            Sharpness = player.Sharpness,
            SharpnessLabel = Text(player.SharpnessLabel),
            Fatigue = player.Fatigue,
            MatchLoad = Text(player.MatchLoadDescription),
            InjuryRisk = player.OverallInjuryRisk,
            InjuryRiskReason = Text(player.InjuryRiskFactorReason),
            InjuryRiskNote = Text(player.InjuryRiskOverview),
            IsInjured = player.IsInjured,
            Injury = injury?.IsActive == true
                ? new PlayerInjury
                {
                    Description = Text(injury.InjuryDescription),
                    Cause = Text(injury.InjuryCauseString),
                    ReceivedIn = Text(injury.InjuryReceivedTypeString),
                    Date = Text(injury.InjuryDate),
                    ReturnDays = injury.InjuryReturnDays,
                    Return = Text(injury.InjuryDurationLong),
                    NextMatchAdvice = Text(injury.InjuryReturnMinutesRecommendedForNextMatch),
                    IsRecurring = player.CurrentInjuryIsRecurring
                }
                : null
        };
    }

    /// <summary>The game says he is injured but the injury's details didn't come (unanswered), so "no injury" would be wrong.</summary>
    public static bool InjuryDetailsMissing(BridgeFitnessDto player)
    {
        return player.IsInjured == true && player.CurrentInjury?.IsActive != true;
    }

    private static string? Text(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
