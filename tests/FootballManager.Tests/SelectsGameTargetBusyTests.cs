using FootballManager.Api.Extensions;
using FootballManager.Application.Targets;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace FootballManager.Tests;

public class SelectsGameTargetBusyTests
{
    // The gate found the game busy: the status must answer at once, so no target is probed for it.
    [Fact]
    public async Task A_request_the_gate_found_busy_probes_no_target()
    {
        var targets = Substitute.For<IGameTargets>();
        targets.IsMultiTarget.Returns(true);
        var called = false;
        var middleware = new SelectsGameTarget(_ =>
        {
            called = true;
            return Task.CompletedTask;
        });
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/v1/status";
        context.Items[OneGameRequestAtATime.GameBusyKey] = true;

        await middleware.InvokeAsync(context, targets, new RequestTarget());

        Assert.True(called);
        await targets.DidNotReceiveWithAnyArgs().SelectAsync(default, default, default);
        await targets.DidNotReceiveWithAnyArgs().GetAsync(default);
    }
}
