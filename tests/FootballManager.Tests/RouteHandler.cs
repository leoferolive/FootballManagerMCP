using System.Net;
using System.Text;

namespace FootballManager.Tests;

/// <summary>Answers each request from its path and query, and keeps what was sent.</summary>
public sealed class RouteHandler(Func<string, string> answer, Func<string, HttpStatusCode>? status = null) : HttpMessageHandler
{
    public List<string> Paths { get; } = [];

    public List<(HttpMethod Method, Dictionary<string, string> Headers, long? ContentLength)> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.PathAndQuery;
        Paths.Add(path);
        Requests.Add((request.Method, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)), request.Content?.Headers.ContentLength));

        return Task.FromResult(new HttpResponseMessage(status?.Invoke(path) ?? HttpStatusCode.OK)
        {
            Content = new StringContent(answer(path), Encoding.UTF8, "application/json")
        });
    }
}
