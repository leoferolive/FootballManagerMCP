using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Staff;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Staff;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Infrastructure.Clients;

// Reads the user's club's staff list: one record per person, with the user's manager and team as contexts. On request it
// also reads the responsibilities matrix from the game's responsibilities edit session: one read for the tabs, one per
// tab for its groups, one per group for its responsibilities (about 0.3 s each; 28 reads for the first team, 46 for all).
internal sealed class StaffBridgeClient(GameBridge bridge) : IStaffGameClient
{
    public async Task<ClubStaff> GetStaffAsync(bool includeResponsibilities, bool allTeams, CancellationToken cancellationToken = default)
    {
        var members = await bridge.GetListAsync<BridgeStaffMemberDto>(
            BridgeQuery.FromHuman().List(StaffConstants.List).WithHumanAndTeam().Props(StaffConstants.MemberProperties),
            cancellationToken);

        var staff = new ClubStaff { Members = members.Items.Select(item => Member(item.Values)).ToList() };

        if (includeResponsibilities)
        {
            try
            {
                staff.Responsibilities = await ReadResponsibilitiesAsync(allTeams, cancellationToken);
            }
            catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
            {
                staff.Warnings.Add($"The staff is listed, but the responsibilities couldn't be read ({exception.Message}); ask again in a moment.");
            }
        }

        return staff;
    }

    private async Task<StaffResponsibilities> ReadResponsibilitiesAsync(bool allTeams, CancellationToken cancellationToken)
    {
        var tabs = await bridge.GetListAsync<BridgeResponsibilityTabDto>(
            BridgeQuery.FromHuman().WithHumanAndTeam().List(StaffConstants.TabList).Props(StaffConstants.TabProperties), cancellationToken);

        var result = new List<ResponsibilityTab>();

        for (var tabIndex = 0; tabIndex < tabs.Items.Count; tabIndex++)
        {
            var tabPath = $"{StaffConstants.TabList}[{tabIndex}]";
            var groups = await bridge.GetListAsync<BridgeResponsibilityGroupDto>(
                BridgeQuery.FromHuman().WithHumanAndTeam().List($"{tabPath}.{StaffConstants.GroupList}").Props(StaffConstants.GroupProperties),
                cancellationToken);

            var tab = new ResponsibilityTab { Id = tabs.Items[tabIndex].Values.Id, Name = tabs.Items[tabIndex].Values.Name };

            for (var groupIndex = 0; groupIndex < groups.Items.Count; groupIndex++)
            {
                var group = groups.Items[groupIndex].Values;
                var firstTeam = group.TeamType is null or <= StaffConstants.FirstTeamTypeMax;

                if (!firstTeam && !allTeams)
                {
                    continue;
                }

                var items = await bridge.GetListAsync<BridgeResponsibilityDto>(
                    BridgeQuery.FromHuman().WithHumanAndTeam()
                        .List($"{tabPath}.{StaffConstants.GroupList}[{groupIndex}].{StaffConstants.ItemList}")
                        .Props(StaffConstants.ItemProperties),
                    cancellationToken);

                tab.Groups.Add(new ResponsibilityGroup
                {
                    Id = group.Id,
                    Name = group.Name,
                    TeamId = group.TeamId,
                    TeamName = group.TeamName,
                    FirstTeam = firstTeam,
                    RecommendedStaffInControl = group.Recommended,
                    Items = items.Items.Select(item => Responsibility(item.Values)).ToList()
                });
            }

            result.Add(tab);
        }

        return new StaffResponsibilities { Available = true, Tabs = result };
    }

    private static Responsibility Responsibility(BridgeResponsibilityDto dto)
    {
        return new Responsibility
        {
            Name = dto.Name,
            UserInControl = dto.UserInControl,
            CanChange = dto.CanChange,
            InCharge = dto.InChargeId is null && dto.InChargeName is null
                ? null
                : new ResponsibilityOwner { Id = dto.InChargeId, Name = dto.InChargeName, Job = dto.InChargeJob }
        };
    }

    private static StaffMember Member(BridgeStaffMemberDto dto)
    {
        var attributes = new StaffAttributes
        {
            Attacking = Value(dto.Attacking),
            Defending = Value(dto.Defending),
            Fitness = Value(dto.Fitness),
            Tactical = Value(dto.Tactical),
            Technical = Value(dto.Technical),
            GoalkeepingCoaching = Value(dto.GoalkeepingCoaching),
            WorkingWithYoungsters = Value(dto.WorkingWithYoungsters),
            Determination = Value(dto.Determination),
            Motivating = Value(dto.Motivating),
            Adaptability = Value(dto.Adaptability),
            TacticalKnowledge = Value(dto.TacticalKnowledge),
            Negotiating = Value(dto.Negotiating),
            Physiotherapy = Value(dto.Physiotherapy),
            SportsScience = Value(dto.SportsScience),
            JudgingPlayerAbility = Value(dto.JudgingPlayerAbility),
            JudgingPlayerPotential = Value(dto.JudgingPlayerPotential),
            JudgingStaffAbility = Value(dto.JudgingStaffAbility)
        };

        return new StaffMember
        {
            Id = dto.Id,
            Name = dto.Name,
            Job = dto.Job,
            ContractEnd = MappingConfig.ContractEnd(dto.HasContractEnd, dto.ContractEnd),
            Attributes = attributes.HasAny ? attributes : null
        };
    }

    // The game shows "-" for an attribute that doesn't apply to the person (or that the user can't see): not a zero.
    private static int? Value(BridgeStaffAttributeDto? attribute)
    {
        return attribute is { PropertyValue: >= 1 and <= 20 } && attribute.DisplayString != "-" ? attribute.PropertyValue : null;
    }
}
