using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Domain.Staff;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos.Staff;
using FootballManager.Infrastructure.Dtos.Tactics;
using FootballManager.Infrastructure.Mappings;
using Mapster;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FootballManager.Tests;

// get_staff's includeCoaching, department filter and extra fields (port of upstream 0135048), as the plugin answers them.
public class StaffCoachingTests
{
    static StaffCoachingTests()
    {
        FootballManager.Infrastructure.Mappings.MapsterSetup.Ensure();
        FootballManager.Api.Mappings.MapsterSetup.Ensure();
    }

    // Two coaches and a scout: ContextJob.JobType 2 is a coach (the board's combined coaching quota row is 104), 5 a scout.
    private const string Members = """
        {"count":3,"items":[
          {"values":{"UniqueId":1,"Name":"Coach A","JobString":"Treinador","Age":44,"Nation.Name":"Portugal","ContextJob":{"JobType":2,"JobString":"Treinador"},
            "ContextJobTeamTypeString":"Equipa principal","CoachingBadges":{"CoachingQualificationBadgeString":"UEFA Pro"},"CoachingStyleString":"Estilo A",
            "BestTrainingCoachingCategoryName":"Defensivo","ContextContractWeeklyWage":{"PropertyValue":900,"DisplayValue":"24K EUR p/m"},
            "FullContract.StartDate":"2027-07-01","FullContract.EndDate":"2030-06-30","FullContract.HasEndDate":true,
            "FullContract.ContractStatusWithType":{"SortValue":1,"DisplayValue":"Contrato profissional"},"FullContract.ContractType":{"SortValue":2,"DisplayValue":"Prazo fixo"},
            "SetPiecesAttribute":{"PropertyValue":14,"DisplayString":"14"},"PeopleManagementAttribute":{"PropertyValue":0,"DisplayString":"-"},"AnalysingDataAttribute":{"PropertyValue":9,"DisplayString":"9"}}},
          {"values":{"UniqueId":2,"Name":"Coach B","JobString":"Treinador de GR","ContextJob":{"JobType":34,"JobString":"x"}}},
          {"values":{"UniqueId":3,"Name":"Scout C","JobString":"Olheiro","ContextJob":{"JobType":5,"JobString":"Olheiro"},"FullContract.StartDate":"1900-01-01"}}]}
        """;

    private const string SubGroups = """
        {"values":{"StaffCoachingSubGroup.Count":2,"StaffCoachingSubGroup.MaxValue":6,"StaffCoachingSubGroup.LongString":"4 vagas","StaffCoachingSubGroup.StaffSubGroupCountFeedbackString":"Abaixo do ideal",
          "StaffCoachingSubGroup.StaffSubGroupJobsData":[{"JobType":104,"JobString":"Treinadores","Count":2,"MaxValue":6}],
          "StaffRecruitmentSubGroup.Count":1,"StaffRecruitmentSubGroup.MaxValue":3,
          "StaffRecruitmentSubGroup.StaffSubGroupJobsData":[{"JobType":5,"JobString":"Olheiro","Count":1,"MaxValue":3}],
          "StaffMedicalSubGroup.Count":0,"StaffMedicalSubGroup.MaxValue":0}}
        """;

    // The lead coach's ratings and the workloads (1 light to 4 very heavy); coach A covers two categories.
    private const string Summary = """
        {"values":{"CoachAssignments":{"LeadCoachRating":{"AttackingTacticalCategory":{"MinValue":15,"MaxValue":15},"FitnessCategory":{"MinValue":8,"MaxValue":10}},
          "CoachWorkload":{"AttackingTacticalCategory":4,"FitnessCategory":1,"SetPiecesCategory":2}}}}
        """;

    private const string Rows = """
        {"count":1,"items":[{"values":{"Coach.UniqueId":1,"Coach.Name":"Coach A",
          "AttackingTacticalCategory":{"IsAssigned":true,"StarRange":{"MinValue":15,"MaxValue":15}},
          "FitnessCategory":{"IsAssigned":true,"StarRange":{"MinValue":8,"MaxValue":10}},
          "SetPiecesCategory":{"IsAssigned":false,"StarRange":{"MinValue":0,"MaxValue":0}}}}]}
        """;

    private static (StaffBridgeClient Client, RouteHandler Game) Build(string summary = Summary, string rows = Rows)
    {
        var game = new RouteHandler(path =>
        {
            var url = Uri.UnescapeDataString(path);
            return url.Contains("list=Team.StaffAllList", StringComparison.Ordinal) ? Members
                : url.Contains("TeamTraining.CoachAssignments.Assignments", StringComparison.Ordinal) ? rows
                : url.Contains("base=Team.TeamTraining", StringComparison.Ordinal) ? summary
                : url.Contains("StaffCoachingSubGroup", StringComparison.Ordinal) ? SubGroups
                : throw new InvalidOperationException(url);
        });
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        return (new StaffBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState())), game);
    }

    [Fact]
    public void More_people_named_to_a_department_than_the_board_counts_is_said_not_left_to_look_like_a_mistake()
    {
        StaffMember Coach(int id) => new() { Id = id, Department = StaffDepartment.Coaching };
        var summary = new StaffDepartmentSummary { Department = StaffDepartment.Coaching, Count = 1 };

        var warnings = StaffRows.QuotaWarnings([Coach(1), Coach(2), Coach(3)], [summary]);

        Assert.Single(warnings);
        Assert.Contains("3 people", warnings[0]);
        Assert.Empty(StaffRows.QuotaWarnings([Coach(1)], [summary]));
        Assert.Empty(StaffRows.QuotaWarnings([Coach(1), Coach(2)], [new StaffDepartmentSummary { Department = StaffDepartment.Coaching }]));
    }

    [Fact]
    public async Task The_extra_fields_of_a_person_are_read_with_the_wage_as_amount_and_display()
    {
        var (client, game) = Build();

        var staff = await client.GetStaffAsync(false, false);

        var coach = staff.Members[0];
        Assert.Equal((44, "Portugal", "Equipa principal"), (coach.Age, coach.Nationality, coach.Team));
        Assert.Equal(("UEFA Pro", "Estilo A", "Defensivo"), (coach.CoachingLicence, coach.CoachingStyle, coach.BestCoachingCategory));
        Assert.Equal((900m, "24K EUR p/m"), (coach.Wage!.Amount, coach.Wage.Display));
        Assert.Equal(("2027-07-01", "Contrato profissional"), (coach.ContractStart, coach.ContractType));
        Assert.Equal((14, null, 9), (coach.Attributes!.SetPieces, coach.Attributes.PeopleManagement, coach.Attributes.AnalysingData));
        Assert.Null(staff.Members[2].ContractStart);
        Assert.Contains("SetPiecesAttribute", Uri.UnescapeDataString(game.Paths.Single()));
    }

    [Fact]
    public async Task Without_includeCoaching_only_the_members_department_is_named_and_nothing_else_is_read()
    {
        var (client, game) = Build();
        var staff = await client.GetStaffAsync(false, false);

        await client.AddCoachingAsync(staff, includeCoaching: false);

        Assert.Equal([StaffDepartment.Coaching, StaffDepartment.Coaching, StaffDepartment.Recruitment], staff.Members.Select(m => m.Department));
        Assert.Empty(staff.Departments);
        Assert.Empty(staff.CoachingCategories);
        Assert.DoesNotContain(game.Paths, p => p.Contains("CoachAssignments"));
    }

    [Fact]
    public async Task includeCoaching_gives_the_departments_the_categories_with_workload_and_the_coaches_assignments()
    {
        var (client, _) = Build();
        var staff = await client.GetStaffAsync(false, false);

        await client.AddCoachingAsync(staff, includeCoaching: true);

        var coaching = staff.Departments.Single(d => d.Department == StaffDepartment.Coaching);
        Assert.Equal((2, 6, "4 vagas", "Abaixo do ideal"), (coaching.Count, coaching.MaxAllowed, coaching.Vacancies, coaching.BoardFeedback));
        Assert.Equal(["Coaching", "Recruitment", "Medical"], staff.Departments.Select(d => d.Department.ToString()));

        var attacking = staff.CoachingCategories.Single(c => c.Category == "AttackingTactical");
        Assert.Equal((15, 15), (attacking.Rating!.Min, attacking.Rating.Max));
        Assert.Equal(CoachingWorkload.VeryHeavy, attacking.Workload);
        Assert.Equal("Coach A", Assert.Single(attacking.Coaches).Name);
        var fitness = staff.CoachingCategories.Single(c => c.Category == "Fitness");
        Assert.Equal(("8-10", CoachingWorkload.Light), (fitness.Rating!.Display, fitness.Workload));
        Assert.Equal(CoachingWorkload.Average, staff.CoachingCategories.Single(c => c.Category == "SetPieces").Workload);
        Assert.Empty(staff.CoachingCategories.Single(c => c.Category == "SetPieces").Coaches);
        Assert.Null(staff.CoachingCategories.Single(c => c.Category == "Goalkeeping").Workload);

        Assert.Equal(["AttackingTactical", "Fitness"], staff.Members[0].CoachingAssignments.Select(a => a.Category));
        Assert.Empty(staff.Members[1].CoachingAssignments);
    }

    [Fact]
    public async Task A_first_read_of_the_assignments_left_pending_is_read_again()
    {
        var calls = 0;
        var game = new RouteHandler(path =>
        {
            var url = Uri.UnescapeDataString(path);
            return url.Contains("list=Team.StaffAllList") ? Members
                : url.Contains("TeamTraining.CoachAssignments.Assignments") ? Rows
                : url.Contains("base=Team.TeamTraining") ? (calls++ == 0 ? """{"values":{},"pending":["CoachAssignments"]}""" : Summary)
                : SubGroups;
        });
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var client = new StaffBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));
        var staff = await client.GetStaffAsync(false, false);

        await client.AddCoachingAsync(staff, includeCoaching: true);

        Assert.Equal(2, calls);
        Assert.Equal(CoachingWorkload.VeryHeavy, staff.CoachingCategories.Single(c => c.Category == "AttackingTactical").Workload);
    }

    [Fact]
    public async Task The_department_filter_keeps_that_departments_people_and_names_the_ones_left_out()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default, default, default).ReturnsForAnyArgs(_ => new ClubStaff
        {
            Members =
            [
                new StaffMember { Id = 1, Name = "A", JobType = 2, Department = StaffDepartment.Coaching },
                new StaffMember { Id = 2, Name = "B", JobType = 5, Department = StaffDepartment.Recruitment },
                new StaffMember { Id = 3, Name = "Board", JobType = 99 },
                new StaffMember { Id = 4, Name = "Unread" }
            ],
            DepartmentsRead = true
        });

        var result = (await new StaffService(game).GetStaffAsync(false, false, "recruitment")).Value;

        Assert.Equal("B", Assert.Single(result.Members).Name);
        Assert.Contains("1 people whose job belongs to no department", Assert.Single(result.Warnings, w => w.Contains("no department")));
        Assert.Contains("1 people came without a job type", Assert.Single(result.Warnings, w => w.Contains("job type")));
        await game.Received(1).AddCoachingAsync(Arg.Any<ClubStaff>(), false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_filter_is_not_applied_when_the_boards_quotas_were_not_read()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default, default, default).ReturnsForAnyArgs(_ => new ClubStaff { Members = [new StaffMember { Id = 1, Name = "A" }, new StaffMember { Id = 2, Name = "B" }] });

        var result = (await new StaffService(game).GetStaffAsync(false, false, "Medical")).Value;

        Assert.Equal(2, result.Members.Count);
        Assert.Contains(result.Warnings, w => w.Contains("wasn't applied") && w.Contains("quotas"));
    }

    [Fact]
    public async Task Quotas_left_pending_name_no_department_and_say_so_instead_of_blaming_the_board()
    {
        var game = new RouteHandler(path =>
        {
            var url = Uri.UnescapeDataString(path);
            return url.Contains("list=Team.StaffAllList") ? Members
                : url.Contains("StaffCoachingSubGroup") ? """{"values":{},"pending":["StaffCoachingSubGroup.StaffSubGroupJobsData"]}"""
                : Summary;
        });
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GameBridge.HttpClientName).Returns(_ => new HttpClient(game) { BaseAddress = new Uri("http://localhost:5121") });
        var client = new StaffBridgeClient(new GameBridge(factory, NullLogger<GameBridge>.Instance, new OwnTeamState()));
        var staff = await client.GetStaffAsync(false, false);

        await client.AddCoachingAsync(staff, includeCoaching: false);

        Assert.False(staff.DepartmentsRead);
        Assert.All(staff.Members, m => Assert.Null(m.Department));
        Assert.Contains(staff.Warnings, w => w.Contains("staff quotas"));
    }

    [Fact]
    public async Task A_workload_the_game_did_not_answer_is_left_out_and_named_in_a_warning()
    {
        var (client, _) = Build();
        var staff = await client.GetStaffAsync(false, false);

        await client.AddCoachingAsync(staff, includeCoaching: true);

        Assert.Null(staff.CoachingCategories.Single(c => c.Category == "Goalkeeping").Workload);
        Assert.Contains(staff.Warnings, w => w.Contains("no workload for") && w.Contains("Goalkeeping"));
    }

    [Fact]
    public async Task An_unknown_or_numeric_department_is_a_validation_error_and_nothing_is_read()
    {
        var game = Substitute.For<IStaffGameClient>();

        var unknown = await new StaffService(game).GetStaffAsync(false, false, "Kitchen");
        var numeric = await new StaffService(game).GetStaffAsync(false, false, "1");

        Assert.True(unknown.IsFailed);
        Assert.True(numeric.IsFailed);
        await game.DidNotReceiveWithAnyArgs().GetStaffAsync(default, default, default);
    }

    [Fact]
    public async Task Without_a_filter_or_includeCoaching_the_coaching_reads_are_not_made()
    {
        var game = Substitute.For<IStaffGameClient>();
        game.GetStaffAsync(default, default, default).ReturnsForAnyArgs(new ClubStaff { Members = [new StaffMember { Id = 1 }] });

        await new StaffService(game).GetStaffAsync(false, false);

        await game.DidNotReceiveWithAnyArgs().AddCoachingAsync(default!, default, default);
    }

    [Fact]
    public void The_answer_names_the_department_and_leaves_out_what_is_empty()
    {
        var staff = new ClubStaff
        {
            Members = [new StaffMember { Id = 1, Name = "A", Department = StaffDepartment.Medical }],
            CoachingCategories = [new CoachingCategory { Category = "Fitness", Workload = CoachingWorkload.Heavy }]
        };

        var response = staff.Adapt<FootballManager.Api.Responses.Staff.ClubStaffResponse>();

        Assert.Equal("Medical", response.Members[0].Department);
        Assert.Null(response.Members[0].CoachingAssignments);
        Assert.Null(response.Departments);
        Assert.Equal("Heavy", Assert.Single(response.CoachingCategories!).Workload);
        Assert.Null(response.CoachingCategories![0].Coaches);
    }
}
