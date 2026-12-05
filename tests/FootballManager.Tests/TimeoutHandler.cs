namespace FootballManager.Tests;

/// <summary>Never answers: waits until the caller (here, the HttpClient timeout) cancels the request.</summary>
public sealed class TimeoutHandler : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("Unreachable.");
    }
}
