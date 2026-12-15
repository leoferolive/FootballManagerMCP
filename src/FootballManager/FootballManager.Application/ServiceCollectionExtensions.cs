using FootballManager.Application.CareerNotes;
using FootballManager.Application.Services;
using FootballManager.Application.Status;
using Microsoft.Extensions.DependencyInjection;

namespace FootballManager.Application;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        KnownGameVersions? knownGameVersions = null,
        CareerNotesOptions? careerNotes = null)
    {
        // Built once at startup; a bad configuration is reported (log and get_game_status), not fatal.
        services.AddSingleton(knownGameVersions ?? KnownGameVersions.BuiltIn);
        // The career notes are files, not the game: one instance holds the write lock.
        services.AddSingleton(careerNotes ?? new CareerNotesOptions());
        services.AddSingleton<ICareerNotesService, CareerNotesService>();
        services.AddScoped<ISquadService, SquadService>();
        services.AddScoped<ITacticsService, TacticsService>();
        services.AddScoped<ITacticEditingService, TacticEditingService>();
        services.AddScoped<ISetPieceEditingService, SetPieceEditingService>();
        services.AddScoped<IMatchesService, MatchesService>();
        services.AddScoped<ILiveMatchService, LiveMatchService>();
        services.AddScoped<ITeamsService, TeamsService>();
        services.AddSingleton<PeerPoolCache>();
        services.AddScoped<PercentilesService>();
        services.AddScoped<IPercentilesService>(sp => sp.GetRequiredService<PercentilesService>());
        services.AddScoped<IPeerPoolReader>(sp => sp.GetRequiredService<PercentilesService>());
        services.AddScoped<IFunctionScoresService, FunctionScoresService>();
        services.AddScoped<ICostBenefitService, CostBenefitService>();
        services.AddScoped<IReplacementsService, ReplacementsService>();
        services.AddScoped<IScoutingService, ScoutingService>();
        services.AddScoped<IScoutingEditingService, ScoutingEditingService>();
        services.AddScoped<IPlayerSearchService, PlayerSearchService>();
        services.AddScoped<IInboxService, InboxService>();
        services.AddScoped<IFinancesService, FinancesService>();
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<IFitnessService, FitnessService>();
        services.AddScoped<IOppositionService, OppositionService>();
        services.AddScoped<IPromisesService, PromisesService>();
        services.AddScoped<ITransferStatusService, TransferStatusService>();
        services.AddScoped<IDatabaseSearchService, DatabaseSearchService>();
        services.AddScoped<ITrialsService, TrialsService>();
        services.AddScoped<ITransferStatusEditingService, TransferStatusEditingService>();
        services.AddScoped<ITrainingService, TrainingService>();
        services.AddScoped<ICompetitionsService, CompetitionsService>();
        services.AddScoped<IStatusService, StatusService>();
        services.AddScoped<IContinueGameService, ContinueGameService>();
        services.AddScoped<IPlayerHistoryService, PlayerHistoryService>();
        services.AddScoped<IPlayerService, PlayerService>();
        services.AddScoped<ISquadDepthService, SquadDepthService>();
        return services;
    }
}
