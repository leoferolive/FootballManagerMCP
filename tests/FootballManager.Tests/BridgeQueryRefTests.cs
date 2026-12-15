using FootballManager.Infrastructure.Clients;
using FootballManager.Infrastructure.Constants;
using Xunit;

namespace FootballManager.Tests;

public class BridgeQueryRefTests
{
    [Fact]
    public void RefOn_names_the_root_so_a_read_from_the_game_root_still_reaches_the_users_team()
    {
        var url = BridgeQuery.FromGame().Base("Club[5].MainTeam").RefOn("TeamRequestingReport", GameConstants.HumanRoot, "Club.MainTeam")
            .Props(["X"]).ToString();

        Assert.Contains(Uri.EscapeDataString("TeamRequestingReport:Human/Club.MainTeam"), url);
    }
}
