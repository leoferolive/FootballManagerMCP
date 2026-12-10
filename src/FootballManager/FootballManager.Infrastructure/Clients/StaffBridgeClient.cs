using FootballManager.Application.Exceptions;
using FootballManager.Application.Interfaces;
using FootballManager.Domain.Staff;
using FootballManager.Infrastructure.Constants;
using FootballManager.Infrastructure.Dtos;
using FootballManager.Infrastructure.Dtos.Staff;
using FootballManager.Infrastructure.Mappings;

namespace FootballManager.Infrastructure.Clients;

// Reads the user's club's staff list: one record per person, with the user's manager and team as contexts. On request it
// also reads the responsibilities matrix from the game's responsibilities edit session: one read for the tabs, one per
// tab for its groups, one per group for its responsibilities (about 0.3 s each one by one; 28 reads for the first team, 46 for all, a few at once).
internal sealed class StaffBridgeClient(GameBridge bridge) : IStaffGameClient
{
    // The matrix's group and item reads go this many at a time, like the live match's reads one by one.
    private const int ReadsAtOnce = 6;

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
                staff.Responsibilities = await ReadResponsibilitiesAsync(allTeams, staff.Warnings, cancellationToken);
            }
            catch (GameUnavailableException exception) when (!cancellationToken.IsCancellationRequested)
            {
                staff.Warnings.Add($"The staff is listed, but the responsibilities couldn't be read ({exception.Message}); ask again in a moment.");
            }
        }

        return staff;
    }

    private async Task<StaffResponsibilities> ReadResponsibilitiesAsync(bool allTeams, List<string> warnings, CancellationToken cancellationToken)
    {
        var tabs = await bridge.GetListAsync<BridgeResponsibilityTabDto>(
            BridgeQuery.FromHuman().WithHumanAndTeam().List(StaffConstants.TabList).Props(StaffConstants.TabProperties), cancellationToken);

        if (tabs.Items.Count == 0)
        {
            warnings.Add("The game listed no responsibility tabs: it may be busy; ask again in a moment.");
            return new StaffResponsibilities();
        }

        // Each stage reads a few lists at once; results keep the game's order and the first failure stops the rest.
        var groupLists = await ReadInParallelAsync(
            Enumerable.Range(0, tabs.Items.Count).ToList(),
            (tabIndex, token) => bridge.GetListAsync<BridgeResponsibilityGroupDto>(
                BridgeQuery.FromHuman().WithHumanAndTeam().List($"{TabPath(tabIndex)}.{StaffConstants.GroupList}").Props(StaffConstants.GroupProperties),
                token),
            cancellationToken);

        // The first team's id, from the groups the game types as club-wide (-1) or first team (0): the fallback for a group without a type.
        var firstTeamIds = groupLists.SelectMany(list => list.Items)
            .Where(group => group.Values.TeamType is <= StaffConstants.FirstTeamTypeMax && group.Values.TeamId is not null)
            .Select(group => group.Values.TeamId)
            .ToHashSet();

        var wanted = new List<(int Tab, int Group, BridgeResponsibilityGroupDto Dto, bool FirstTeam)>();
        var untyped = 0;

        for (var tabIndex = 0; tabIndex < groupLists.Count; tabIndex++)
        {
            for (var groupIndex = 0; groupIndex < groupLists[tabIndex].Items.Count; groupIndex++)
            {
                var group = groupLists[tabIndex].Items[groupIndex].Values;
                var firstTeam = group.TeamType is { } type ? type <= StaffConstants.FirstTeamTypeMax : firstTeamIds.Contains(group.TeamId);

                if (group.TeamType is null)
                {
                    untyped++;
                }

                if (firstTeam || allTeams)
                {
                    wanted.Add((tabIndex, groupIndex, group, firstTeam));
                }
            }
        }

        if (untyped > 0)
        {
            warnings.Add($"{untyped} responsibility group(s) came without a team type: the team's id decided whether they are the first team's"
                         + (allTeams ? "." : ", and those not matching it were left out (use allTeams=true to include them)."));
        }

        var itemLists = await ReadInParallelAsync(
            wanted,
            (entry, token) => bridge.GetListAsync<BridgeResponsibilityDto>(
                BridgeQuery.FromHuman().WithHumanAndTeam()
                    .List($"{TabPath(entry.Tab)}.{StaffConstants.GroupList}[{entry.Group}].{StaffConstants.ItemList}")
                    .Props(StaffConstants.ItemProperties),
                token),
            cancellationToken);

        var unanswered = tabs.Items.Count(row => Unanswered(row, StaffConstants.TabProperties))
                         + groupLists.Sum(list => list.Items.Count(row => Unanswered(row, StaffConstants.GroupProperties)))
                         + itemLists.Sum(list => list.Items.Count(row => Unanswered(row, StaffConstants.ItemProperties)));

        if (unanswered > 0)
        {
            warnings.Add($"The game left properties unanswered in {unanswered} responsibility row(s): some values (such as who is in charge) may be missing, not unassigned; ask again in a moment.");
        }

        var result = tabs.Items.Select(tab => new ResponsibilityTab { Id = tab.Values.Id, Name = tab.Values.Name }).ToList();

        for (var i = 0; i < wanted.Count; i++)
        {
            var (tabIndex, _, group, firstTeam) = wanted[i];

            result[tabIndex].Groups.Add(new ResponsibilityGroup
            {
                Id = group.Id,
                Name = group.Name,
                TeamId = group.TeamId,
                TeamName = group.TeamName,
                FirstTeam = firstTeam,
                RecommendedStaffInControl = group.Recommended,
                Items = itemLists[i].Items.Select(item => Responsibility(item.Values)).ToList()
            });
        }

        return new StaffResponsibilities { Available = true, Tabs = result };
    }

    // Whether the game left unanswered (timed out or rejected) any of the properties that were asked for.
    private static bool Unanswered<TValues>(BridgeRecordDto<TValues> row, string[] asked) where TValues : new()
        => (row.Pending ?? []).Concat(row.Errors?.Keys ?? Enumerable.Empty<string>()).Any(path => asked.Contains(path));

    private static string TabPath(int tabIndex) => $"{StaffConstants.TabList}[{tabIndex}]";

    // At most ReadsAtOnce reads in flight; the answers come back in the order of the inputs. The first failure cancels
    // the reads not yet sent and is the one thrown.
    private static async Task<List<TResult>> ReadInParallelAsync<TInput, TResult>(
        IReadOnlyList<TInput> inputs, Func<TInput, CancellationToken, Task<TResult>> read, CancellationToken cancellationToken)
    {
        using var turn = new SemaphoreSlim(ReadsAtOnce);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Exception? first = null;

        async Task<TResult?> One(TInput input)
        {
            try
            {
                await turn.WaitAsync(stop.Token);

                try
                {
                    // A slot freed by the failure must not start a read the failure already cancelled.
                    stop.Token.ThrowIfCancellationRequested();
                    return await read(input, stop.Token);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || first is null)
                {
                    // Stop the others before this slot is released, or a queued read takes it and starts anyway.
                    Interlocked.CompareExchange(ref first, exception, null);
                    await stop.CancelAsync();
                    return default;
                }
                finally
                {
                    turn.Release();
                }
            }
            catch (OperationCanceledException exception)
            {
                // Cancelled while waiting for a slot: by the first failure, or by the caller (then it is the first).
                Interlocked.CompareExchange(ref first, exception, null);
                return default;
            }
        }

        var results = await Task.WhenAll(inputs.Select(One));

        if (first is not null)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
        }

        return results.Select(result => result!).ToList();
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
