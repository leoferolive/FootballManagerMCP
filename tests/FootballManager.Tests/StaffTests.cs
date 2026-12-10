using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using FluentResults;
using FootballManager.Api.Mappings;
using FootballManager.Api.Responses.Staff;
using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Application.ResultErrors;
using FootballManager.Application.Services;
using FootballManager.Domain.Staff;
using FootballManager.Infrastructure.Clients;
using Mapster;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FootballManager.Tests;

// The club's staff: the plugin's answer for the staff list (the anonymised shape read live, FM27 27.2.0) through the
// client, the service and the response. The responsibilities screen's values are pending unless that screen is open.
public class StaffTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static string FixturePath([CallerFilePath] string path = "") =>
        Path.Combine(Path.GetDirectoryName(path)!, "Fixtures", "Staff", "staff-list.json");

    private static readonly string List = File.ReadAllText(FixturePath());

    private const string ResponsibilitiesPending = """
        {"values":{},"pending":["ResponsibilitiesAssignedToStaffCount","ResponsibilitiesAssignedToHumanCount","IsManagerResponsibleForSetPieces"]}
        """;

    static StaffTests()
    {
        MapsterSetup.Ensure();
    }

    private static (StaffBridgeClient Client, RouteHandler Handler) Client(Func<string, string> answer)
    {
        var handler = new RouteHandler(answer);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var bridge = new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState());
        return (new StaffBridgeClient(bridge), handler);
    }

    private static string Answer(string path, string responsibilities = ResponsibilitiesPending) =>
        Uri.UnescapeDataString(path).Contains("list=Team.StaffAllList", StringComparison.Ordinal) ? List : responsibilities;

    [Fact]
    public async Task The_staff_list_maps_id_name_job_contract_and_attributes()
    {
        var (client, handler) = Client(path => Answer(path));

        var staff = await client.GetStaffAsync();

        Assert.Equal(4, staff.Members.Count);
        var coach = staff.Members[0];
        Assert.Equal(9001, coach.Id);
        Assert.Equal("Ana Treinadora", coach.Name);
        Assert.Equal("Treinador", coach.Job);
        Assert.Equal("2029-12-31", coach.ContractEnd);
        Assert.Equal(12, coach.Attributes!.Attacking);
        Assert.Equal(16, coach.Attributes.WorkingWithYoungsters);
        Assert.Equal(11, coach.Attributes.JudgingStaffAbility);

        Assert.Contains(handler.Paths, path => Uri.UnescapeDataString(path).Contains("list=Team.StaffAllList", StringComparison.Ordinal));
        Assert.All(handler.Paths, path => Assert.Contains("contexts=true", path, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_attribute_the_game_shows_as_a_dash_is_null_not_zero()
    {
        var (client, _) = Client(path => Answer(path));

        var keeperCoach = (await client.GetStaffAsync()).Members[1];

        Assert.Equal(16, keeperCoach.Attributes!.GoalkeepingCoaching);
        Assert.Null(keeperCoach.Attributes.JudgingPlayerAbility);
        var scout = (await client.GetStaffAsync()).Members[2];
        Assert.Equal(14, scout.Attributes!.JudgingPlayerAbility);
        Assert.Null(scout.Attributes.Attacking);
    }

    [Fact]
    public async Task A_board_member_has_no_contract_and_no_attributes()
    {
        var (client, _) = Client(path => Answer(path));

        var president = (await client.GetStaffAsync()).Members[3];

        Assert.Equal("Presidente", president.Job);
        Assert.Null(president.ContractEnd);
        Assert.Null(president.Attributes);
    }

    [Fact]
    public async Task Responsibilities_the_game_answers_are_read_and_pending_ones_are_unavailable()
    {
        var (answered, _) = Client(path => Answer(path, """
            {"values":{"ResponsibilitiesAssignedToStaffCount":4,"ResponsibilitiesAssignedToHumanCount":7,"IsManagerResponsibleForSetPieces":false}}
            """));
        var (pending, _) = Client(path => Answer(path));

        var read = (await answered.GetStaffAsync()).Responsibilities;
        var missing = (await pending.GetStaffAsync()).Responsibilities;

        Assert.True(read.Available);
        Assert.Equal(4, read.AssignedToStaffCount);
        Assert.Equal(7, read.AssignedToHumanCount);
        Assert.False(read.ManagerHandlesSetPieces);
        Assert.False(missing.Available);
        Assert.Null(missing.AssignedToStaffCount);
        Assert.Null(missing.ManagerHandlesSetPieces);
    }

    [Fact]
    public async Task Unanswered_responsibilities_warn_and_never_guess_from_the_jobs()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default).ReturnsForAnyArgs(new ClubStaff { Members = [new StaffMember { Id = 1 }] });

        var staff = (await new StaffService(game).GetStaffAsync()).Value;

        var warning = Assert.Single(staff.Warnings);
        Assert.Contains("responsibilities screen", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Answered_responsibilities_and_an_empty_list_warn_accordingly()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default).ReturnsForAnyArgs(new ClubStaff
        {
            Responsibilities = new StaffResponsibilities { AssignedToHumanCount = 3 }
        });

        var staff = (await new StaffService(game).GetStaffAsync()).Value;

        var warning = Assert.Single(staff.Warnings);
        Assert.Contains("no staff", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_closed_game_is_unavailable()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default).ThrowsAsyncForAnyArgs(new GameUnavailableException("closed"));

        var result = await new StaffService(game).GetStaffAsync();

        Assert.IsType<GameUnavailableError>(result.Errors.Single());
    }

    [Fact]
    public void The_response_counts_members_and_leaves_out_empty_warnings()
    {
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);
        var staff = new ClubStaff
        {
            Members = [new StaffMember { Id = 5, Name = "X", Attributes = new StaffAttributes { Tactical = 9 } }],
            Responsibilities = new StaffResponsibilities { AssignedToStaffCount = 2 }
        };

        var response = staff.Adapt<ClubStaffResponse>(config);

        Assert.Equal(1, response.Count);
        Assert.Equal(9, response.Members[0].Attributes!.Tactical);
        Assert.True(response.Responsibilities.Available);
        Assert.Equal(2, response.Responsibilities.AssignedToStaffCount);
        Assert.Null(response.Warnings);
    }

    [Fact]
    public async Task The_endpoint_answers_the_staff_and_a_closed_game_is_a_503()
    {
        var service = Substitute.For<IStaffService>();
        service.GetStaffAsync(default).ReturnsForAnyArgs(
            Result.Ok(new ClubStaff { Members = [new StaffMember { Id = 7, Name = "Ana", Job = "Treinador" }] }),
            Result.Fail<ClubStaff>(new GameUnavailableError("closed")));

        using var custom = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(service)));
        using var client = custom.CreateClient();

        var body = await client.GetFromJsonAsync<JsonNode>("/api/v1/club/staff");
        Assert.Equal(1, body!["count"]!.GetValue<int>());
        Assert.Equal("Treinador", body["members"]![0]!["job"]!.GetValue<string>());
        Assert.Null(body["members"]![0]!["attributes"]);
        Assert.False(body["responsibilities"]!["available"]!.GetValue<bool>());

        using var closed = await client.GetAsync("/api/v1/club/staff");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, closed.StatusCode);
    }
}
