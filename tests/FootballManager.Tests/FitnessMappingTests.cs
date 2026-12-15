using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Infrastructure.Dtos.Players;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Tests;

public class FitnessMappingTests
{
    [Fact]
    public void A_fit_player_has_no_injury()
    {
        var fitness = FitnessMapping.Player(new BridgeFitnessDto
        {
            Name = "Rui Patricio",
            IsInjured = false,
            CurrentInjury = new BridgeInjuryDto { IsActive = false, InjuryReturnMinutesRecommendedForNextMatch = "Sem recomendacao" }
        });

        Assert.Null(fitness.Injury);
    }

    [Fact]
    public void An_injured_player_carries_the_injury_with_the_games_text_untouched()
    {
        var fitness = FitnessMapping.Player(new BridgeFitnessDto
        {
            Name = "Marco Palestra",
            IsInjured = true,
            InjuryRiskFactorReason = "Lesao recente",
            CurrentInjury = new BridgeInjuryDto
            {
                IsActive = true,
                InjuryDescription = "Uma virilha tensa",
                InjuryReturnDays = 1,
                InjuryDurationLong = "Regressa dentro de 1 dia"
            }
        });

        Assert.Equal("Uma virilha tensa", fitness.Injury!.Description);
        Assert.Equal(1, fitness.Injury.ReturnDays);
        Assert.Equal("Regressa dentro de 1 dia", fitness.Injury.Return);
        Assert.Equal("Lesao recente", fitness.InjuryRiskReason);
    }

    [Fact]
    public void A_condition_the_game_has_no_percentage_for_is_null_and_keeps_the_games_label()
    {
        var injured = FitnessMapping.Player(new BridgeFitnessDto { Condition = -1, ConditionLabel = "Lesionados" });
        var fit = FitnessMapping.Player(new BridgeFitnessDto { Condition = 0, ConditionLabel = "Exausto" });

        Assert.Null(injured.Condition);
        Assert.Equal("Lesionados", injured.ConditionLabel);
        Assert.Equal(0, fit.Condition);
    }

    [Fact]
    public void Empty_texts_become_null()
    {
        var fitness = FitnessMapping.Player(new BridgeFitnessDto { InjuryRiskFactorReason = "" });

        Assert.Null(fitness.InjuryRiskReason);
    }

    [Fact]
    public void The_squad_is_ranked_by_the_risk_number_and_players_without_one_come_last_with_a_warning()
    {
        var ranked = FitnessService.Ranked(new SquadFitness
        {
            TeamName = "Ituano",
            Players =
            [
                new PlayerFitness { Name = "B", InjuryRisk = 9 },
                new PlayerFitness { Name = "A", InjuryRisk = null },
                new PlayerFitness { Name = "C", InjuryRisk = 100 },
                new PlayerFitness { Name = "D", InjuryRisk = 25 }
            ]
        });

        // 100 before 25 before 9: numeric, where the text "9" would sort after "100".
        Assert.Equal(["C", "D", "B", "A"], ranked.Players.Select(player => player.Name));
        Assert.Contains(ranked.Warnings, warning => warning.Contains('1'));
    }

    [Fact]
    public void An_empty_squad_warns()
    {
        var ranked = FitnessService.Ranked(new SquadFitness());

        Assert.Single(ranked.Warnings);
    }
}

public class FitnessUnansweredTests
{
    [Fact]
    public void A_player_flagged_injured_without_the_injury_is_unanswered_not_fit()
    {
        var dto = new BridgeFitnessDto { Id = 9, Name = "Rui", IsInjured = true, CurrentInjury = null };
        var fitness = FitnessMapping.Player(dto);

        Assert.True(fitness.IsInjured);
        Assert.Null(fitness.Injury);
        Assert.True(FitnessMapping.InjuryDetailsMissing(dto));
        Assert.False(FitnessMapping.InjuryDetailsMissing(new BridgeFitnessDto { IsInjured = false }));
        Assert.False(FitnessMapping.InjuryDetailsMissing(new BridgeFitnessDto { IsInjured = true, CurrentInjury = new BridgeInjuryDto { IsActive = true } }));
    }

    [Fact]
    public void Unanswered_paths_and_missing_injury_details_become_warnings_naming_the_players()
    {
        var result = new FootballManager.Domain.Players.SquadFitness();
        var items = new List<FootballManager.Infrastructure.Dtos.BridgeRecordDto<BridgeFitnessDto>>
        {
            new() { Values = new BridgeFitnessDto { Name = "Rui", IsInjured = true }, Pending = ["CurrentInjury", "OverallInjuryRisk"] },
            new() { Values = new BridgeFitnessDto { Name = "Ana", IsInjured = false } }
        };

        FootballManager.Infrastructure.Clients.FitnessBridgeClient.Warn(result, items);

        Assert.Contains(result.Warnings, w => w.Contains("CurrentInjury") && w.Contains("Rui") && !w.Contains("Ana"));
        Assert.Contains(result.Warnings, w => w.Contains("OverallInjuryRisk") && w.Contains("Rui"));
        Assert.Contains(result.Warnings, w => w.Contains("Injury details unanswered") && w.Contains("Rui"));
    }
}
