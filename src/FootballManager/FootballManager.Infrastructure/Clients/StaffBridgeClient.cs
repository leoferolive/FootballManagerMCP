using FootballManager.Application.Interfaces;
using FootballManager.Domain.Staff;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos.Staff;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Infrastructure.Clients;

// Reads the user's club's staff list: one record per person, with the user's manager and team as contexts. Who handles
// which responsibility is not read (those properties were never seen answering).
internal sealed class StaffBridgeClient(GameBridge bridge) : IStaffGameClient
{
    public async Task<ClubStaff> GetStaffAsync(CancellationToken cancellationToken = default)
    {
        var members = await bridge.GetListAsync<BridgeStaffMemberDto>(
            BridgeQuery.FromHuman().List(StaffConstants.List).WithHumanAndTeam().Props(StaffConstants.MemberProperties),
            cancellationToken);

        return new ClubStaff { Members = members.Items.Select(item => Member(item.Values)).ToList() };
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
