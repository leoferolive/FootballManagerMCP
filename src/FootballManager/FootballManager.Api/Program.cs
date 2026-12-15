using System.Text.Json.Serialization;
using Asp.Versioning;
using FootballManager.Api;
using FootballManager.Api.ExceptionHandler;
using FootballManager.Api.Extensions;
using FootballManager.Api.Mappings;
using FootballManager.Api.PlanTokens;
using FootballManager.Api.Responses.Common;
using FootballManager.Application;
using FootballManager.Application.Status;
using FootballManager.Infrastructure;
using FootballManager.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog;

// Content root = the folder of the executable, not the working directory: a published API started from elsewhere (the
// MCP server's auto-start, a logon task, a shortcut) must still find the appsettings.json next to it. The build and
// publish both copy it there, so with `dotnet run` it is read from the copy in bin\ (restart `dotnet run` after editing;
// `--no-build` keeps the old copy); in Docker (WORKDIR /app) both folders are the same.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

// No bootstrap logger: nothing logs before the host is built, and UseSerilog assigns the process-wide Log.Logger at
// Build. A bootstrap (reloadable) logger would be frozen by UseSerilog, which races when several hosts start in one
// process (parallel test collections: "The logger is already frozen").
builder.Host.UseSerilog((context, loggerConfig) =>
{
    loggerConfig
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.WithProperty("Application", "FootballManager.Api")
        // The console comes from configuration (Serilog:WriteTo); Seq only when Seq:ServerUrl is set.
        .WriteToSeqIfConfigured(context.Configuration);
});

// Configure Mapster (Api and Infrastructure maps, once per process)
MapsterSetup.Ensure();

builder.Services.AddControllers(options => options.Conventions.Add(new ProblemResponsesConvention()))
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.Converters.Add(new RatingResponseConverter());
    });

// TypedResults serialise with the HTTP JSON options, not the MVC ones above. Unrequested fields (attributes, hidden
// data) are left out rather than sent as nulls, keeping answers small for the model reading them.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.Converters.Add(new RatingResponseConverter());
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});

builder.Services.AddEndpointsApiExplorer();
// The controllers' and models' XML docs, in the Swagger page.
builder.Services.AddSwaggerGen(options =>
{
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, $"{typeof(Program).Assembly.GetName().Name}.xml"));
    NumericRatingsSwagger.Configure(options);
});

// Add health checks
builder.Services.AddSingleton<GameGate>();
builder.Services.AddHealthChecks();

// Add API versioning
builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true;
});

// Add application services
// KnownGameVersions in appsettings.json adds to (or overrides) the built-in table of tested game builds.
var knownGameVersions = KnownGameVersionsConfiguration.Read(builder.Configuration);

builder.Services.AddApplicationServices(knownGameVersions, CareerNotesConfiguration.Read(builder.Configuration));

// Add infrastructure services
var infrastructureSettings = builder.Configuration
    .GetSection("InfrastructureSettings")
    .Get<InfrastructureSettings>();

if (infrastructureSettings == null)
{
    throw new InvalidOperationException("InfrastructureSettings configuration is missing");
}

builder.Services.AddInfrastructureServices(infrastructureSettings);

// Plan tokens: a write is applied only with the token of the dry run that showed it (PlanTokens:Required=false lifts that).
builder.Services.Configure<PlanTokenOptions>(builder.Configuration.GetSection(PlanTokenOptions.SectionName));
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PlanTokenService>();
builder.Services.AddScoped<PlanGuard>();

// Add exception handler
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

foreach (var problem in knownGameVersions.Problems)
{
    app.Logger.LogWarning("KnownGameVersions configuration problem: {Problem}", problem);
}

// Configure the HTTP request pipeline
// The Swagger page documents the whole API (and its calls change the game), so it is off unless asked for:
// Swagger:Enabled=true, or the "Swagger" launch profile.
if (app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// The API's version on every answer (the MCP server's start-up check compares it with its own, to warn about an old
// API left running after an update).
app.Use((context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-MCPFM-Version"] = ApiBuildInfo.Version;
        return Task.CompletedTask;
    });
    return next(context);
});

app.UseSerilogRequestLogging();

app.UseExceptionHandler();

// numericRatings=true writes ratings and attributes as numbers and ranges instead of the game's text.
app.UseMiddleware<NumericRatingsQuery>();

// Writes come only from the MCP server (see the middleware); the Host filter (AllowedHosts) comes before this one.
app.UseMiddleware<RequireMcpClientForWrites>();

// Reading another team switches the game's current team for a moment: requests to the game go one at a time.
app.UseMiddleware<OneGameRequestAtATime>();

// With several games (PC, Steam Deck) a request goes to the one game connected; only one may be at a time. After the turn
// above, so the choice is made when the request runs, not before it waited.
app.UseMiddleware<SelectsGameTarget>();

app.MapControllers();

app.MapHealthChecks("/health");

app.Run();

// Lets the integration tests start the API in memory.
public partial class Program;
