using FootballManager.Application.Interfaces;
using FootballManager.Application.Targets;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Mappings;
using FootballManager.Infrastructure.Settings;
using FootballManager.Infrastructure.Targets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FootballManager.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        InfrastructureSettings settings)
    {
        services.AddSingleton(settings);

        // The single bridge (also the one target, "default", when no Targets are configured).
        AddBridgeClient(services, GameBridge.HttpClientName, client => ConfigureBridge(
            client, settings.GameBridgeBaseUrl, settings.GameBridgeHostHeader, settings.GameBridgeToken, settings.TimeoutSeconds));

        // Several games: one client per target, each with its own address and password (GameBridgeToken when it has none).
        foreach (var target in settings.Targets)
        {
            var captured = target;
            var token = string.IsNullOrWhiteSpace(captured.Token) ? settings.GameBridgeToken : captured.Token;
            AddBridgeClient(services, GameTargets.ClientNamePrefix + captured.Name.Trim(), client => ConfigureBridge(
                client, captured.BaseUrl, captured.HostHeader, token, settings.TimeoutSeconds));
        }

        services.AddSingleton<OwnTeamState>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<GameTargets>();
        services.AddSingleton<IGameTargets>(provider => provider.GetRequiredService<GameTargets>());
        services.AddScoped<RequestTarget>();

        // The user's-team state is the target's, so it doesn't leak from one game to the other.
        services.AddScoped(provider =>
        {
            var targets = provider.GetRequiredService<GameTargets>();
            var request = provider.GetRequiredService<RequestTarget>();

            return new GameBridge(
                provider.GetRequiredService<IHttpClientFactory>(), provider.GetRequiredService<ILogger<GameBridge>>(),
                targets.OwnTeamOf(request.Name), targets, request);
        });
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
        services.AddScoped<IPlayerGameClient, PlayerProfileBridgeClient>();
        services.AddScoped<IPlayerSearchGameClient, PlayerSearchBridgeClient>();
        services.AddScoped<IInboxGameClient, InboxBridgeClient>();
        services.AddScoped<IFinancesGameClient, FinancesBridgeClient>();
        services.AddScoped<IStaffGameClient, StaffBridgeClient>();
        services.AddScoped<IFitnessGameClient, FitnessBridgeClient>();
        services.AddScoped<IOppositionGameClient, OppositionBridgeClient>();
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

    // A new connection per request, for every bridge (the single one and each target, whose probes use the same clients):
    // the plugin under Wine/Proton (the Steam Deck) stalls the parallel reads of a request when they share pooled keep-alive
    // connections (get_tactics took 64 s against 5 s, #223). With a zero lifetime a connection is closed when its response
    // is done instead of going back to the pool. The cost is one TCP handshake per read (microseconds on loopback, about
    // a round trip on the LAN or Tailscale), small next to the game's own read time.
    private static void AddBridgeClient(IServiceCollection services, string name, Action<HttpClient> configure)
    {
        services.AddHttpClient(name, configure)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.Zero });
    }

    private static void ConfigureBridge(HttpClient client, string baseUrl, string? hostHeader, string? token, int timeoutSeconds)
    {
        client.BaseAddress = new Uri(baseUrl);
        client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);

        if (!string.IsNullOrWhiteSpace(hostHeader))
        {
            client.DefaultRequestHeaders.Host = hostHeader;
        }

        if (!string.IsNullOrWhiteSpace(token))
        {
            // Trimmed as the plugin trims its own: a Secret read from a file often ends in a newline, which a header can't carry.
            client.DefaultRequestHeaders.Add(InfrastructureSettings.TokenHeader, token.Trim());
        }
    }
}
