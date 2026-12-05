using System.IO.Pipelines;
using System.Net;
using McpServer;
using McpServer.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace FootballManager.Tests;

/// <summary>
/// A cancelled tool call must reach the HTTP call as a cancellation, never as the handler's 504 timeout, while the
/// handler's own timeouts (reads and writes apart) keep answering 504.
/// </summary>
public class ClientCancellationTests
{
    private static readonly Uri Api = new("http://localhost:5120");

    private static HttpClient Client(HttpMessageHandler inner, TimeSpan? read = null, TimeSpan? write = null)
    {
        return new HttpClient(new ApiUnreachableHandler { InnerHandler = inner, ReadTimeoutOverride = read, WriteTimeoutOverride = write })
        {
            BaseAddress = Api,
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    [Fact]
    public async Task A_cancel_during_a_call_propagates_and_is_not_a_timeout()
    {
        using var client = Client(new TimeoutHandler());
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync("/api/v1/squad", cancel.Token));
    }

    [Fact]
    public async Task A_cancel_before_the_call_never_reaches_the_API()
    {
        var recording = new RecordingHandler();
        using var client = Client(recording);
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync("/api/v1/squad", cancel.Token));

        Assert.Empty(recording.Requests);
    }

    [Fact]
    public async Task A_cancel_while_reading_the_body_propagates()
    {
        using var client = Client(new SlowBodyHandler());
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        // The default path (ResponseContentRead): the body is read inside the handler, under the cancellation.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync("/api/v1/squad", cancel.Token));
    }

    [Fact]
    public async Task A_body_that_stalls_past_the_timeout_is_a_504()
    {
        using var client = Client(new SlowBodyHandler(), read: TimeSpan.FromMilliseconds(100));

        using var response = await client.GetAsync("/api/v1/squad");

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
    }

    [Fact]
    public async Task Reads_and_writes_have_separate_timeouts()
    {
        // The write limit is tiny, the read limit long: a GET must outlive the write limit and only end by the cancel.
        using var client = Client(new TimeoutHandler(), read: TimeSpan.FromMinutes(1), write: TimeSpan.FromMilliseconds(50));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync("/api/v1/squad", cancel.Token));

        // And the other way round: the read limit is tiny, the write limit long.
        using var other = Client(new TimeoutHandler(), read: TimeSpan.FromMilliseconds(50), write: TimeSpan.FromMinutes(1));
        using var cancelWrite = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => other.PostAsync("/api/v1/tactics", new StringContent("{}"), cancelWrite.Token));

        using var read = await other.GetAsync("/api/v1/squad");
        Assert.Equal(HttpStatusCode.GatewayTimeout, read.StatusCode);
    }

    [Fact]
    public async Task A_cancelled_tool_call_over_MCP_reaches_the_HTTP_call_and_the_client_sees_a_cancellation()
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTransient<ApiUnreachableHandler>();
        services.AddHttpClient("FootballManagerApi", c =>
            {
                c.BaseAddress = Api;
                c.Timeout = Timeout.InfiniteTimeSpan;
            })
            .AddHttpMessageHandler<ApiUnreachableHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => new NotifyingHandler(reached, observed));

        var clientToServer = new Pipe();
        var serverToClient = new Pipe();
        services.AddMcpServer()
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
            .WithToolsFromAssembly(typeof(TacticsTools).Assembly);
        await using var provider = services.BuildServiceProvider();
        var server = provider.GetRequiredService<ModelContextProtocol.Server.McpServer>();
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var serverTask = server.RunAsync(lifetime.Token);

        await using var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()), cancellationToken: lifetime.Token);
        using var cancel = new CancellationTokenSource();

        var call = client.CallToolAsync("get_tactics", cancellationToken: cancel.Token).AsTask();
        await Task.WhenAny(reached.Task, call);
        Assert.True(reached.Task.IsCompleted, call.IsCompleted ? "The tool call ended before reaching the HTTP call." : "The HTTP call was never reached.");
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.True(await observed.Task.WaitAsync(lifetime.Token), "The HTTP call should have seen the tool's cancellation.");

        await lifetime.CancelAsync();
    }

    private sealed class NotifyingHandler(TaskCompletionSource reached, TaskCompletionSource<bool> observed) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            reached.TrySetResult();

            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                observed.TrySetResult(true);
                throw;
            }

            throw new InvalidOperationException("Unreachable.");
        }
    }

    private sealed class SlowBodyHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new SlowContent() });
        }
    }

    private sealed class SlowContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            return SerializeToStreamAsync(stream, context, CancellationToken.None);
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }
}
