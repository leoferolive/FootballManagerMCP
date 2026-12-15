using FootballManager.Infrastructure.Dtos.Competitions;
using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Dtos;

namespace FootballManager.Tests;

public class UnansweredReadsTests
{
    private static BridgeRecordDto<BridgeContractedPlayerDto> Row(int? id, string? pending = null, string? error = null)
    {
        return new BridgeRecordDto<BridgeContractedPlayerDto>
        {
            Values = new BridgeContractedPlayerDto { Id = id },
            Pending = pending is null ? null : [pending],
            Errors = error is null ? null : new Dictionary<string, string> { [error] = "rejected" }
        };
    }

    [Theory]
    [InlineData("FullContract.EndDate")]
    [InlineData("FullContract.HasEndDate")]
    public void A_rejected_contract_end_path_leaves_the_player_unanswered(string path)
    {
        Assert.True(CompetitionsBridgeClient.Unanswered(Row(1, error: path)));
        Assert.True(CompetitionsBridgeClient.Unanswered(Row(1, pending: path)));
    }

    [Fact]
    public void A_row_with_its_contract_end_answered_is_kept()
    {
        Assert.False(CompetitionsBridgeClient.Unanswered(Row(1)));
        Assert.False(CompetitionsBridgeClient.Unanswered(Row(1, error: "Other")));
    }

    [Theory]
    [InlineData(7, new[] { 7, 7, 7 }, true)]
    [InlineData(7, new[] { 7, 0, 7 }, false)]
    public void A_profile_is_attached_only_when_no_known_id_differs(int playerId, int[] ids, bool expected)
    {
        // 0 stands for a known id of another player; unknown ids are null (see the next test).
        var read = ids.Select(id => id == 0 ? (int?)99 : id).ToArray();

        Assert.Equal(expected, PlayerProfileBridgeClient.IsPlayer(playerId, read));
    }

    [Fact]
    public void An_unknown_id_neither_confirms_nor_refutes_but_one_must_confirm()
    {
        Assert.True(PlayerProfileBridgeClient.IsPlayer(7, null, 7, null));
        Assert.False(PlayerProfileBridgeClient.IsPlayer(7, 7, 8, null));
        Assert.False(PlayerProfileBridgeClient.IsPlayer(7, null, null, null));
        Assert.False(PlayerProfileBridgeClient.IsPlayer(7, 8, 7));
    }
}
