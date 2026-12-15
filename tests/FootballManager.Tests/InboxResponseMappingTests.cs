using FootballManager.Api.Mappings;
using FootballManager.Api.Responses.Messages;
using FootballManager.Domain.Messages;
using Mapster;

namespace FootballManager.Tests;

public class InboxResponseMappingTests
{
    static InboxResponseMappingTests()
    {
        MapsterSetup.Ensure();
    }

    [Fact]
    public void The_inbox_warnings_reach_the_response()
    {
        var inbox = new Inbox { Warnings = ["no message is open"] };

        Assert.Equal(["no message is open"], inbox.Adapt<InboxResponse>().Warnings);
        Assert.Null(new Inbox().Adapt<InboxResponse>().Warnings);
    }
}
