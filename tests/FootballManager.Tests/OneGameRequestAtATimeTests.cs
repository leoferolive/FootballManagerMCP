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

    // Each middleware instance has its own gate, so the instances below stand for one pipeline: they share it through
    // the same instance, with a different "next" per request.
    [Fact]
    public async Task The_status_doesnt_queue_behind_a_request_using_the_game()
    {
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        var statusRan = false;
        var step = 0;
        var gate = new OneGameRequestAtATime(async _ =>
        {
            switch (Interlocked.Increment(ref step))
            {
                case 1:
                    started.SetResult();
                    await release.Task;
                    break;
                case 2:
                    statusRan = true;
                    break;
            }
        });

        var running = gate.InvokeAsync(Request("/api/v1/squad"));
        await started.Task;

        var status = Request("/api/v1/status");
        await gate.InvokeAsync(status).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(statusRan);
        Assert.True(status.Items.ContainsKey(OneGameRequestAtATime.GameBusyKey));

        // Another request still waits its turn.
        var waiting = gate.InvokeAsync(Request("/api/v1/inbox"));
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);

        release.SetResult();
        await running;
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));

        // With the game free, the status takes the gate like any request and isn't marked busy.
        var free = Request("/api/v1/status");
        await gate.InvokeAsync(free);
        Assert.False(free.Items.ContainsKey(OneGameRequestAtATime.GameBusyKey));
    }
}
