using McpServer;

namespace FootballManager.Tests;

public class NumericRatingsHandlerTests
{
    [Theory]
    [InlineData("http://localhost:5120/api/v1/squad?includeAttributes=true", "http://localhost:5120/api/v1/squad?includeAttributes=true&numericRatings=true")]
    [InlineData("http://localhost:5120/api/v1/scouting", "http://localhost:5120/api/v1/scouting?numericRatings=true")]
    [InlineData("http://localhost:5120/api/v1/squad?numericRatings=false", "http://localhost:5120/api/v1/squad?numericRatings=false")]
    [InlineData("http://localhost:5120/api/v1/squad?x=numericRatings%3Dtrue", "http://localhost:5120/api/v1/squad?x=numericRatings%3Dtrue&numericRatings=true")]
    [InlineData("http://localhost:5120/api/v1/squad?notnumericRatings=1", "http://localhost:5120/api/v1/squad?notnumericRatings=1&numericRatings=true")]
    [InlineData("http://localhost:5120/health", "http://localhost:5120/health")]
    public void Every_api_call_asks_for_numeric_ratings_unless_it_says_otherwise(string uri, string expected)
    {
        Assert.Equal(expected, NumericRatingsHandler.WithNumericRatings(new Uri(uri)).AbsoluteUri);
    }

    [Fact]
    public async Task The_handler_rewrites_the_request_it_forwards()
    {
        var inner = new Capture();
        using var client = new HttpClient(new NumericRatingsHandler { InnerHandler = inner }) { BaseAddress = new Uri("http://localhost:5120") };

        await client.GetAsync("/api/v1/squad?includeAttributes=true");

        Assert.Equal("/api/v1/squad?includeAttributes=true&numericRatings=true", inner.Sent!.PathAndQuery);
    }

    private sealed class Capture : HttpMessageHandler
    {
        public Uri? Sent { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage());
        }
    }
}
