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

    private static string Fixture(string name, [CallerFilePath] string path = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(path)!, "Fixtures", "Staff", name));

    // The game's answers for the matrix: two tabs (board with one group, tactics with the first team's and two youth groups).
    private static string Matrix(string path)
    {
        var query = Uri.UnescapeDataString(path);

        return query switch
        {
            _ when query.Contains("list=Team.StaffAllList", StringComparison.Ordinal) => List,
            _ when query.Contains("list=Club.TeamSettingsEditSession.ResponsibilityTabList&", StringComparison.Ordinal) => Fixture("responsibility-tabs.json"),
            _ when query.Contains("ResponsibilityTabList[0].ResponsibilityGroupList&", StringComparison.Ordinal) => Fixture("responsibility-groups-board.json"),
            _ when query.Contains("ResponsibilityTabList[1].ResponsibilityGroupList&", StringComparison.Ordinal) => Fixture("responsibility-groups-tactics.json"),
            _ when query.Contains("ResponsibilityTabList[0].ResponsibilityGroupList[0].ResponsibilityList", StringComparison.Ordinal) => Fixture("responsibilities-board.json"),
            _ when query.Contains("ResponsibilityTabList[1].ResponsibilityGroupList[0].ResponsibilityList", StringComparison.Ordinal) => Fixture("responsibilities-tactics.json"),
            _ when query.Contains("ResponsibilityTabList[1].ResponsibilityGroupList[", StringComparison.Ordinal) => Fixture("responsibilities-youth.json"),
            _ => throw new InvalidOperationException(query)
        };
    }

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

    [Fact]
    public async Task The_staff_list_maps_id_name_job_contract_and_attributes()
    {
        var (client, handler) = Client(_ => List);

        var staff = await client.GetStaffAsync(false, false);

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
        var (client, _) = Client(_ => List);

        var members = (await client.GetStaffAsync(false, false)).Members;
        var keeperCoach = members[1];

        Assert.Equal(16, keeperCoach.Attributes!.GoalkeepingCoaching);
        Assert.Null(keeperCoach.Attributes.JudgingPlayerAbility);
        var scout = members[2];
        Assert.Equal(14, scout.Attributes!.JudgingPlayerAbility);
        Assert.Null(scout.Attributes.Attacking);
    }

    [Fact]
    public async Task A_board_member_has_no_contract_and_no_attributes()
    {
        var (client, _) = Client(_ => List);

        var president = (await client.GetStaffAsync(false, false)).Members[3];

        Assert.Equal("Presidente", president.Job);
        Assert.Null(president.ContractEnd);
        Assert.Null(president.Attributes);
    }

    [Fact]
    public async Task Responsibilities_are_not_read_unless_asked_for()
    {
        var (client, handler) = Client(_ => List);

        var staff = await client.GetStaffAsync(false, false);

        Assert.False(staff.Responsibilities.Available);
        Assert.Single(handler.Paths);
        Assert.DoesNotContain(handler.Paths, path => path.Contains("Responsibilit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_first_teams_matrix_is_read_tab_by_tab_and_group_by_group()
    {
        var (client, handler) = Client(Matrix);

        var responsibilities = (await client.GetStaffAsync(true, false)).Responsibilities;

        Assert.True(responsibilities.Available);
        Assert.Equal([0, 6], responsibilities.Tabs.Select(tab => tab.Id));
        Assert.Equal("Taticas", responsibilities.Tabs[1].Name);
        var group = Assert.Single(responsibilities.Tabs[1].Groups);
        Assert.Equal(48, group.Id);
        Assert.Equal(5000, group.TeamId);
        Assert.Equal("Clube Exemplo", group.TeamName);
        Assert.True(group.FirstTeam);
        Assert.False(group.RecommendedStaffInControl);

        var advice = group.Items[0];
        Assert.False(advice.UserInControl);
        Assert.True(advice.CanChange);
        Assert.Equal(9001, advice.InCharge!.Id);
        Assert.Equal("Ana Treinadora", advice.InCharge.Name);
        Assert.Equal("Treinador", advice.InCharge.Job);
        Assert.True(group.Items[1].UserInControl);

        // staff list + tabs + 2 group lists + the 2 first-team groups' items; the youth groups' items aren't read.
        Assert.Equal(6, handler.Paths.Count);
        Assert.DoesNotContain(handler.Paths, path => path.Contains("GroupList[1]", StringComparison.Ordinal));
        Assert.Contains(handler.Paths, path => path.Contains("contexts=true", StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_all_teams_the_youth_groups_are_read_too()
    {
        var (client, handler) = Client(Matrix);

        var tactics = (await client.GetStaffAsync(true, true)).Responsibilities.Tabs[1];

        Assert.Equal(3, tactics.Groups.Count);
        Assert.Equal([true, false, false], tactics.Groups.Select(group => group.FirstTeam));
        Assert.Equal(["Clube Exemplo", "Clube Exemplo Sub-20", "Clube Exemplo Sub-17"], tactics.Groups.Select(group => group.TeamName));
        Assert.True(tactics.Groups[1].RecommendedStaffInControl);
        Assert.Equal(8, handler.Paths.Count);

        // Nobody named: no owner, never an empty one.
        Assert.Null(tactics.Groups[1].Items[0].InCharge);
        Assert.False(tactics.Groups[1].Items[0].CanChange);
    }

    [Fact]
    public async Task The_matrix_only_reads_never_writes()
    {
        var (client, handler) = Client(Matrix);

        await client.GetStaffAsync(true, true);

        Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
        Assert.All(handler.Paths, path => Assert.StartsWith("/get?", path, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_matrix_the_game_cant_answer_keeps_the_staff_and_warns()
    {
        var handler = new RouteHandler(_ => List, path => path.Contains("TeamSettingsEditSession", StringComparison.Ordinal) ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var failing = new StaffBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));

        var staff = await failing.GetStaffAsync(true, false);

        Assert.Equal(4, staff.Members.Count);
        Assert.False(staff.Responsibilities.Available);
        Assert.Contains(staff.Warnings, warning => warning.Contains("responsibilities couldn't be read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_pending_end_flag_or_a_1900_date_is_no_contract_end()
    {
        var (client, _) = Client(_ => """
            {"count":2,"items":[
            {"values":{"UniqueID":1,"FullContract.EndDate":"2029-12-31"},"pending":["FullContract.HasEndDate"]},
            {"values":{"UniqueID":2,"FullContract.EndDate":"01/01/1900","FullContract.HasEndDate":true}}]}
            """);

        var staff = await client.GetStaffAsync(false, false);

        Assert.All(staff.Members, member => Assert.Null(member.ContractEnd));
    }

    [Fact]
    public async Task An_attribute_outside_1_to_20_is_null()
    {
        var (client, _) = Client(_ => """
            {"count":1,"items":[{"values":{"UniqueID":1,"AttackingAttribute":{"PropertyValue":25,"DisplayString":"25"},
            "TacticalAttribute":{"PropertyValue":9,"DisplayString":"9"}}}]}
            """);

        var attributes = (await client.GetStaffAsync(false, false)).Members[0].Attributes!;

        Assert.Null(attributes.Attacking);
        Assert.Equal(9, attributes.Tactical);
    }

    [Fact]
    public async Task The_service_warns_not_to_infer_responsibilities_from_jobs_unless_they_were_read()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default, default).ReturnsForAnyArgs(_ => new ClubStaff { Members = [new StaffMember { Id = 1 }] });

        var staff = (await new StaffService(game).GetStaffAsync(false, false)).Value;

        var warning = Assert.Single(staff.Warnings);
        Assert.Contains("wasn't asked for", warning, StringComparison.Ordinal);
        Assert.Contains("job titles", warning, StringComparison.Ordinal);

        var asked = (await new StaffService(game).GetStaffAsync(true, false)).Value;

        Assert.Empty(asked.Warnings);
        await game.Received(1).GetStaffAsync(true, false, default);
    }

    [Fact]
    public async Task An_empty_list_warns_too()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default, default).ReturnsForAnyArgs(new ClubStaff());

        var staff = (await new StaffService(game).GetStaffAsync(false, false)).Value;

        Assert.Contains(staff.Warnings, warning => warning.Contains("no staff", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_closed_game_is_unavailable()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default, default).ThrowsAsyncForAnyArgs(new GameUnavailableException("closed"));

        var result = await new StaffService(game).GetStaffAsync(false, false);

        Assert.IsType<GameUnavailableError>(result.Errors.Single());
    }

    [Fact]
    public void The_response_counts_members_and_leaves_out_empty_warnings()
    {
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);
        var staff = new ClubStaff
        {
            Members = [new StaffMember { Id = 5, Name = "X", Attributes = new StaffAttributes { Tactical = 9 } }]
        };

        var response = staff.Adapt<ClubStaffResponse>(config);

        Assert.Equal(1, response.Count);
        Assert.Equal(9, response.Members[0].Attributes!.Tactical);
        Assert.False(response.Responsibilities.Available);
        Assert.Null(response.Responsibilities.Tabs);
        Assert.Null(response.Warnings);
    }

    [Fact]
    public async Task The_response_carries_the_matrix_with_owners_left_out_when_nobody_is_named()
    {
        var (client, _) = Client(Matrix);
        var staff = await client.GetStaffAsync(true, true);
        var config = new TypeAdapterConfig();
        new MappingConfig().Register(config);

        var response = staff.Adapt<ClubStaffResponse>(config);

        Assert.True(response.Responsibilities.Available);
        var tactics = response.Responsibilities.Tabs![1];
        Assert.Equal(6, tactics.Id);
        Assert.Equal(3, tactics.Groups.Count);
        Assert.Equal("Ana Treinadora", tactics.Groups[0].Items[0].InCharge!.Name);
        Assert.Null(tactics.Groups[1].Items[0].InCharge);
    }

    [Fact]
    public async Task The_endpoint_answers_the_staff_and_a_closed_game_is_a_503()
    {
        var service = Substitute.For<IStaffService>();
        service.GetStaffAsync(default, default).ReturnsForAnyArgs(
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

    [Fact]
    public async Task A_group_without_a_team_type_is_the_first_teams_when_its_team_is()
    {
        var (client, _) = Client(path => Uri.UnescapeDataString(path) switch
        {
            var q when q.Contains("ResponsibilityTabList[1].ResponsibilityGroupList&", StringComparison.Ordinal) =>
                Fixture("responsibility-groups-tactics.json").Replace("\"ResponsibilityGroupTeamType\":-1,", "")
                    .Replace("\"ResponsibilityGroupTeamType\":18,", "").Replace("\"ResponsibilityGroupTeamType\":29,", ""),
            var q => Matrix(q)
        });

        var staff = await client.GetStaffAsync(true, false);

        // Tab 0's group is typed -1 so team 5000 is the first team: tab 1's untyped group of team 5000 stays, the youth ones are left out and warned about.
        var tactics = staff.Responsibilities.Tabs[1];
        Assert.Equal(5000, Assert.Single(tactics.Groups).TeamId);
        Assert.True(tactics.Groups[0].FirstTeam);
        Assert.Contains(staff.Warnings, warning => warning.Contains("3 responsibility group(s) came without a team type", StringComparison.Ordinal)
                                                   && warning.Contains("left out", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_responsibility_the_game_left_unanswered_is_warned_about()
    {
        var (client, _) = Client(path => Uri.UnescapeDataString(path) switch
        {
            var q when q.Contains("ResponsibilityTabList[0].ResponsibilityGroupList[0].ResponsibilityList", StringComparison.Ordinal) =>
                Fixture("responsibilities-board.json").Replace("\"source\"", "\"pending\":[\"StaffMemberInCharge.UniqueId\"],\"source\""),
            var q => Matrix(q)
        });

        var staff = await client.GetStaffAsync(true, false);

        Assert.True(staff.Responsibilities.Available);
        Assert.Contains(staff.Warnings, warning => warning.Contains("left properties unanswered in 1 responsibility row(s)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task No_tabs_means_no_matrix_and_a_warning()
    {
        var (client, _) = Client(path => Uri.UnescapeDataString(path).Contains("Staff", StringComparison.Ordinal) ? List : "{\"count\":0,\"items\":[]}");

        var staff = await client.GetStaffAsync(true, false);

        Assert.False(staff.Responsibilities.Available);
        Assert.Contains(staff.Warnings, warning => warning.Contains("no responsibility tabs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_first_failing_read_stops_the_matrix_and_the_answers_keep_the_games_order()
    {
        var (client, handler) = Client(Matrix);

        var tabs = (await client.GetStaffAsync(true, true)).Responsibilities.Tabs;

        Assert.Equal([0, 6], tabs.Select(tab => tab.Id));
        Assert.Equal(["Direcao"], tabs[0].Groups.Select(group => group.Name));

        var failing = new RouteHandler(path => path.Contains("root=continue", StringComparison.Ordinal) ? "{}" : Matrix(path), path => Uri.UnescapeDataString(path).Contains("ResponsibilityTabList[0].ResponsibilityGroupList&", StringComparison.Ordinal)
            ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(failing) { BaseAddress = new Uri("http://localhost:5121") });
        var broken = new StaffBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));

        var staff = await broken.GetStaffAsync(true, true);

        Assert.False(staff.Responsibilities.Available);
        Assert.DoesNotContain(failing.Paths, path => path.Contains("ResponsibilityList", StringComparison.Ordinal));
        Assert.True(handler.Paths.Count > 0);
    }

    [Fact]
    public async Task Asking_for_all_teams_without_responsibilities_warns()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default, default, default).ReturnsForAnyArgs(_ => new ClubStaff { Members = [new StaffMember { Id = 1 }] });

        var staff = (await new StaffService(game).GetStaffAsync(false, true)).Value;

        Assert.Contains(staff.Warnings, warning => warning.Contains("allTeams only widens", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_endpoint_passes_the_flags_to_the_service()
    {
        var service = Substitute.For<IStaffService>();
        service.GetStaffAsync(default, default, default).ReturnsForAnyArgs(Result.Ok(new ClubStaff()));

        using var custom = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(service)));
        using var client = custom.CreateClient();

        await client.GetAsync("/api/v1/club/staff?includeResponsibilities=true&allTeams=true");
        await client.GetAsync("/api/v1/club/staff");

        await service.Received(1).GetStaffAsync(true, true, null, false, Arg.Any<CancellationToken>());
        await service.Received(1).GetStaffAsync(false, false, null, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_tool_builds_the_query_from_its_flags()
    {
        var handler = new RecordingHandler("{}");
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("FootballManagerApi").Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5120") });

        await McpServer.Tools.StaffTools.GetStaff(factory);
        await McpServer.Tools.StaffTools.GetStaff(factory, includeResponsibilities: true, allTeams: true);

        Assert.Equal(
            ["/api/v1/club/staff?includeResponsibilities=false&allTeams=false", "/api/v1/club/staff?includeResponsibilities=true&allTeams=true"],
            handler.Requests.Select(request => request.Uri!.PathAndQuery));
    }

    // Answers the staff list and the tabs at once, and each tab's groups gated, counting the reads in flight.
    private sealed class SlowTabsHandler(int tabs, int failingTab) : HttpMessageHandler
    {
        private readonly TaskCompletionSource _sixInFlight = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _inFlight;
        public int MaxInFlight { get; private set; }
        public int GroupReads;
        public int ItemReads;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.PathAndQuery);
            string body;
            var status = HttpStatusCode.OK;

            if (path.Contains("list=Team.StaffAllList", StringComparison.Ordinal))
            {
                body = List;
            }
            else if (path.Contains("ResponsibilityTabList&", StringComparison.Ordinal))
            {
                body = "{\"count\":" + tabs + ",\"items\":[" + string.Join(",", Enumerable.Range(0, tabs).Select(id =>
                    "{\"values\":{\"ResponsibilityTabID\":" + id + ",\"ResponsibilityName\":\"T" + id + "\"}}")) + "]}";
            }
            else if (path.Contains("ResponsibilityGroupList&", StringComparison.Ordinal))
            {
                var arrival = Interlocked.Increment(ref GroupReads);
                var now = Interlocked.Increment(ref _inFlight);
                lock (this)
                {
                    MaxInFlight = Math.Max(MaxInFlight, now);
                }

                try
                {
                    var failing = path.Contains($"ResponsibilityTabList[{failingTab}]", StringComparison.Ordinal);
                    if (arrival <= 6)
                    {
                        // The first six reads wait until all six are in flight, so the peak does not depend on timing.
                        if (arrival == 6)
                        {
                            _sixInFlight.SetResult();
                        }

                        await _sixInFlight.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
                    }
                    else if (failing)
                    {
                        status = HttpStatusCode.ServiceUnavailable;
                    }
                    else if (failingTab >= 0)
                    {
                        // Held until the failure cancels it, so no slot frees by itself before then.
                        await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
                    }
                    else
                    {
                        await Task.Yield();
                    }
                }
                finally
                {
                    Interlocked.Decrement(ref _inFlight);
                }

                body = "{\"count\":0,\"items\":[]}";
            }
            else if (path.Contains("ResponsibilityList", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref ItemReads);
                body = "{\"count\":0,\"items\":[]}";
            }
            else
            {
                body = "{}";
            }

            return new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task With_many_tabs_at_most_six_reads_run_at_once_and_a_failure_skips_the_reads_not_yet_started()
    {
        var handler = new SlowTabsHandler(tabs: 20, failingTab: 6);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var client = new StaffBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));

        var staff = await client.GetStaffAsync(true, false);

        Assert.False(staff.Responsibilities.Available);
        Assert.True(handler.MaxInFlight <= 6, $"{handler.MaxInFlight} reads at once");
        // Reads 0-5 finish together and 6-11 start; 6 fails and cancels 7-11, whose freed slots must not start 12-19.
        Assert.True(handler.GroupReads <= 12, $"{handler.GroupReads} group reads sent");
        Assert.Equal(0, handler.ItemReads);
    }

    [Fact]
    public async Task Without_a_failure_many_tabs_are_all_read_six_at_a_time()
    {
        var handler = new SlowTabsHandler(tabs: 20, failingTab: -1);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5121") });
        var client = new StaffBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));

        var staff = await client.GetStaffAsync(true, false);

        Assert.True(staff.Responsibilities.Available);
        Assert.Equal(20, staff.Responsibilities.Tabs.Count);
        Assert.Equal(20, handler.GroupReads);
        Assert.Equal(6, handler.MaxInFlight);
    }
}
