using FootballManager.Application.Interfaces;
using FootballManager.Application.Services;
using FootballManager.Domain.Players;
using FootballManager.Domain.Teams;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos.Scouting;
using FootballManager.Infrastructure.Dtos.Teams;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Tests;

public class OppositionReportTests
{
    [Fact]
    public void Notes_keep_the_games_text_collapse_double_spaces_and_drop_empty_ones()
    {
        var notes = OppositionReportMapping.Notes(
        [
            new BridgeProConDto { ProConsShortString = "Versatilidade", ProConsLongString = "Pode  jogar  a lateral." },
            new BridgeProConDto { ProConsShortString = "Vazio", ProConsLongString = "  " }
        ]);

        var note = Assert.Single(notes);
        Assert.Equal("Versatilidade", note.Topic);
        Assert.Equal("Pode jogar a lateral.", note.Detail);
    }

    [Fact]
    public void A_ban_carries_the_player_the_reason_the_matches_and_the_scope_as_the_game_gave_them()
    {
        var ban = OppositionReportMapping.Ban(
            new BridgeBanDto { ActiveBanReason = "Expulsao", ActiveBanMatchesRemaining = 2, BanScope = new BridgeBanScopeDto { BanScopeString = "Portuguesa" } },
            new BridgeReportPlayerDto { Id = 7, Name = "Joao" });

        Assert.Equal(7, ban.PlayerId);
        Assert.Equal("Expulsao", ban.Reason);
        Assert.Equal(2, ban.MatchesRemaining);
        Assert.Equal("Portuguesa", ban.Scope);
    }

    [Fact]
    public void An_injured_player_keeps_the_return_days_as_a_number()
    {
        var injured = OppositionReportMapping.Injured(new BridgeInjuredPlayerDto
        {
            Id = 3,
            Name = "Rui",
            Positions = "DCD",
            Injury = "Entorse",
            Return = "Regressa dentro de 5 dias",
            ReturnDays = 5
        });

        Assert.Equal(5, injured.ReturnDays);
        Assert.Equal("DCD", injured.Positions);
    }

    [Fact]
    public void An_empty_report_says_the_scouts_have_not_reported_without_reading_any_text()
    {
        var report = new OppositionReport();

        OppositionBridgeClient.Warn(report, pending: null, rejected: null);

        Assert.Single(report.Warnings);
    }

    [Fact]
    public void A_report_with_strengths_has_no_warning()
    {
        var report = new OppositionReport { Strengths = [new ReportNote { Topic = "x", Detail = "y" }] };

        OppositionBridgeClient.Warn(report, pending: null, rejected: null);

        Assert.Empty(report.Warnings);
    }

    [Fact]
    public void An_unanswered_path_is_reported_as_missing_not_as_empty()
    {
        var report = new OppositionReport();

        OppositionBridgeClient.Warn(report, pending: ["ScoutReportStrengths"], rejected: null);

        // One warning for the unanswered path; no "scouts haven't reported" claim for what wasn't answered.
        var warning = Assert.Single(report.Warnings);
        Assert.Contains("ScoutReportStrengths", warning);
    }

    [Fact]
    public void The_reports_scout_never_answered_is_said_without_asking_again()
    {
        var report = new OppositionReport { Strengths = [new ReportNote { Topic = "x", Detail = "y" }] };

        OppositionBridgeClient.Warn(report, pending: ["TeamReportProvider.Name"], rejected: null);

        var warning = Assert.Single(report.Warnings);
        Assert.Contains("TeamReportProvider.Name", warning);
        Assert.DoesNotContain("ask again in a moment", warning);
    }

    [Fact]
    public void Sections_come_repeated_or_separated_by_commas()
    {
        var sections = OppositionSectionNames.Parse(["expectedLineup, tactics", "formations"]);

        Assert.True(sections.IsSuccess);
        Assert.Equal(OppositionSections.ExpectedLineup | OppositionSections.Tactics | OppositionSections.Formations, sections.Value);
        Assert.True(OppositionSectionNames.Parse(["tactics,nonsense"]).IsFailed);
    }

    [Fact]
    public async Task The_service_resolves_the_team_like_get_team_and_reads_its_report()
    {
        var client = new FakeOpposition();
        var service = new OppositionService(new FakeTeams([new KnownTeam(5, "Sporting CP", "Liga")]), client);

        var result = await service.GetReportAsync("sporting", null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(5, client.AskedFor);
    }

    [Fact]
    public async Task An_unknown_team_fails_without_reading()
    {
        var client = new FakeOpposition();
        var service = new OppositionService(new FakeTeams([new KnownTeam(5, "Sporting CP", "Liga")]), client);

        var result = await service.GetReportAsync("Inexistente FC", null, CancellationToken.None);

        Assert.True(result.IsFailed);
        Assert.Null(client.AskedFor);
    }

    private sealed class FakeOpposition : IOppositionGameClient
    {
        public int? AskedFor { get; private set; }

        public Task<OppositionReport> GetOppositionReportAsync(int teamId, OppositionSections sections = OppositionSections.None, CancellationToken cancellationToken = default)
        {
            AskedFor = teamId;
            return Task.FromResult(new OppositionReport { TeamId = teamId });
        }
    }

    private sealed class FakeTeams(List<KnownTeam> teams) : ITeamsGameClient
    {
        public Task<List<KnownTeam>> GetTeamsAsync(CancellationToken cancellationToken = default) => Task.FromResult(teams);

        public Task<List<CompetitionTeams>> GetCompetitionTeamsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<KnownTeam?> GetSearchedTeamAsync(int clubId, CancellationToken cancellationToken = default) => Task.FromResult<KnownTeam?>(null);

        public Task<TeamSeason> GetSeasonAsync(int teamId, IReadOnlyCollection<PlayerStatGroup> statGroups, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<List<Player>> GetSquadAsync(int teamId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<DateOnly?> GetGameDateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
