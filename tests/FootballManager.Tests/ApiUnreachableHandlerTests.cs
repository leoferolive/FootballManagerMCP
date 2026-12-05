using System.Net;
using McpServer;

namespace FootballManager.Tests;

public class ApiUnreachableHandlerTests
{
    [Fact]
    public async Task An_API_that_isnt_running_answers_503_saying_what_to_start()
    {
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler { InnerHandler = new RefusingHandler() });

        using var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost:5120/api/v1/squad"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("isn't answering on http://localhost:5120", body);
        Assert.Contains("docker compose up -d", body);
    }

    [Fact]
    public async Task An_answer_cut_off_mid_body_says_so_and_disposes_the_response()
    {
        var content = new BrokenContent();
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler { InnerHandler = new AnsweringHandler(content) });

        using var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost:5120/api/v1/squad"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("was cut off", body);
        Assert.DoesNotContain("isn't answering", body);
        Assert.DoesNotContain("docker compose", body);
        Assert.DoesNotContain("write", body);
        Assert.True(content.Disposed, "The half-read response should be disposed.");
    }

    [Fact]
    public async Task A_write_cut_off_mid_body_warns_that_it_may_have_been_applied()
    {
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler { InnerHandler = new AnsweringHandler(new BrokenContent()) });

        using var response = await invoker.SendAsync(
            new HttpRequestMessage(HttpMethod.Post, "http://localhost:5120/api/v1/tactics") { Content = new StringContent("{}") }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("may have applied it", body);
        Assert.Contains("read the current state", body);
    }

    [Fact]
    public async Task A_body_that_times_out_disposes_the_response()
    {
        var content = new BrokenContent(stall: true);
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler
        {
            InnerHandler = new AnsweringHandler(content),
            ReadTimeoutOverride = TimeSpan.FromMilliseconds(100)
        });

        using var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost:5120/api/v1/squad"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.True(content.Disposed, "The half-read response should be disposed.");
    }

    private sealed class AnsweringHandler(HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    /// <summary>A body whose connection drops (or stalls) after the headers arrived.</summary>
    private sealed class BrokenContent(bool stall = false) : HttpContent
    {
        public bool Disposed { get; private set; }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            return SerializeToStreamAsync(stream, context, CancellationToken.None);
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            if (stall)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            throw new HttpRequestException("The response ended prematurely.");
        }

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
