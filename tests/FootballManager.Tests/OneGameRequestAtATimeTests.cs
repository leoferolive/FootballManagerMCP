using FootballManager.Api.Extensions;
using Microsoft.AspNetCore.Http;

namespace FootballManager.Tests;

[Collection(GameGateCollection.Name)]
public class OneGameRequestAtATimeTests
{
    private static DefaultHttpContext Request(string path)
    {
        return new DefaultHttpContext { Request = { Path = path } };
    }

    // The gate is shared by every request of the process: tests that send API requests through it run one at a
    // time (the GameGate collection), or this one's "free" check could meet another test holding it.
    [Fact]
    public async Task The_status_doesnt_queue_behind_a_request_using_the_game()
    {
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        var stuck = new OneGameRequestAtATime(async _ =>
        {
            started.SetResult();
            await release.Task;
        });

        var running = stuck.InvokeAsync(Request("/api/v1/squad"));
        await started.Task;

        var statusRan = false;
        var status = Request("/api/v1/status");
        await new OneGameRequestAtATime(_ =>
        {
            statusRan = true;
            return Task.CompletedTask;
        }).InvokeAsync(status).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(statusRan);
        Assert.True(status.Items.ContainsKey(OneGameRequestAtATime.GameBusyKey));

        // Another request still waits its turn.
        var waiting = new OneGameRequestAtATime(_ => Task.CompletedTask).InvokeAsync(Request("/api/v1/inbox"));
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);

        release.SetResult();
        await running;
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));

        // With the game free, the status takes the gate like any request and isn't marked busy.
        var free = Request("/api/v1/status");
        await new OneGameRequestAtATime(_ => Task.CompletedTask).InvokeAsync(free);
        Assert.False(free.Items.ContainsKey(OneGameRequestAtATime.GameBusyKey));
    }
}
