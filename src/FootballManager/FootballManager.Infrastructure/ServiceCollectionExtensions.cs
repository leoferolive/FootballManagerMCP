using FootballManager.Application.Interfaces;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Mappings;
using FootballManager.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FootballManager.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        InfrastructureSettings settings)
    {
        services.AddSingleton(settings);

        services.AddHttpClient(GameBridge.HttpClientName, client =>
        {
            client.BaseAddress = new Uri(settings.GameBridgeBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);

            if (!string.IsNullOrWhiteSpace(settings.GameBridgeHostHeader))
            {
                client.DefaultRequestHeaders.Host = settings.GameBridgeHostHeader;
            }

            if (!string.IsNullOrWhiteSpace(settings.GameBridgeToken))
            {
                // Trimmed as the plugin trims its own: a Secret read from a file often ends in a newline, which a header can't carry.
                client.DefaultRequestHeaders.Add("X-MCPFM-Token", settings.GameBridgeToken.Trim());
            }
        })
        // A new connection per request: the plugin under Wine/Proton (the Steam Deck) stalls the parallel reads of a request
        // when they share pooled keep-alive connections (get_tactics took 64 s against 5 s, #223). On loopback it costs nothing.
        .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.Zero });

        services.AddSingleton<OwnTeamState>();
        services.AddScoped<GameBridge>();
        services.AddSingleton<RemovedFocusLog>();
        services.AddSingleton<SearchPositions>();
        services.AddSingleton<SearchedRecords>();
        services.AddSingleton<CompetitionPlaces>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ResolvedIdsCache>();
        services.AddScoped<GameIds>();
        services.AddScoped<IGameIdsClient>(provider => provider.GetRequiredService<GameIds>());
        services.AddScoped<GameVocabulary>();
        services.AddScoped<TeamInstructionReader>();
        services.AddScoped<ISquadGameClient, SquadBridgeClient>();
        services.AddScoped<ITacticsGameClient, TacticsBridgeClient>();
        services.AddScoped<ILineupGameClient, LineupBridgeClient>();
        services.AddScoped<ITacticEditorGameClient, TacticEditorBridgeClient>();
        services.AddScoped<ISetPieceEditorGameClient, SetPieceEditorBridgeClient>();
        services.AddScoped<IMatchesGameClient, MatchesBridgeClient>();
        services.AddSingleton<LiveMatchPositionMemory>();
        services.AddScoped<ILiveMatchGameClient, LiveMatchBridgeClient>();
        services.AddScoped<TeamsBridgeClient>();
        services.AddScoped<ITeamsGameClient>(provider => provider.GetRequiredService<TeamsBridgeClient>());
        services.AddScoped<IPlayerLeagueGameClient, PlayerLeagueBridgeClient>();
        services.AddScoped<IScoutingGameClient, ScoutingBridgeClient>();
        services.AddScoped<ScoutingEditorBridgeClient>();
        services.AddScoped<IScoutingEditorGameClient>(provider => provider.GetRequiredService<ScoutingEditorBridgeClient>());
        services.AddScoped<IPlayerPlaces>(provider => provider.GetRequiredService<ScoutingEditorBridgeClient>());
        services.AddScoped<IPlayerHistoryGameClient, PlayerHistoryBridgeClient>();
        services.AddScoped<IPlayerSearchGameClient, PlayerSearchBridgeClient>();
        services.AddScoped<IInboxGameClient, InboxBridgeClient>();
        services.AddScoped<IFinancesGameClient, FinancesBridgeClient>();
        services.AddScoped<IStaffGameClient, StaffBridgeClient>();
        services.AddScoped<IPromisesGameClient, PromisesBridgeClient>();
        services.AddScoped<ITransfersGameClient, TransfersBridgeClient>();
        services.AddScoped<ITrainingGameClient, TrainingBridgeClient>();
        services.AddScoped<ICompetitionsGameClient, CompetitionsBridgeClient>();
        services.AddScoped<IStatusGameClient, StatusBridgeClient>();
        services.AddScoped<IGameFlowClient, GameFlowBridgeClient>();
        services.AddScoped<DatabaseSearchBridgeClient>();
        services.AddScoped<IDatabaseSearchGameClient>(provider => provider.GetRequiredService<DatabaseSearchBridgeClient>());

        Mappings.MapsterSetup.Ensure();

        return services;
    }
}
