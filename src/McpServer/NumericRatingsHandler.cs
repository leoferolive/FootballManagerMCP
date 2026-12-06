namespace McpServer;

/// <summary>
/// Asks the API for typed numeric ratings on every call the tools make (numericRatings=true): exact ratings and
/// attributes come as JSON numbers, ranges (knowledge still partial) as {"min", "max"} objects and masked values as
/// null, instead of the game's text ("17", "15-17"). The API's own default stays the text, for its other clients; the
/// output schemas embedded in this project describe the numeric form.
/// </summary>
public sealed class NumericRatingsHandler : DelegatingHandler
{
    public const string Parameter = "numericRatings=true";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is { IsAbsoluteUri: true } uri)
        {
            request.RequestUri = WithNumericRatings(uri);
        }

        return base.SendAsync(request, cancellationToken);
    }

    /// <summary>The URI with numericRatings=true added to the query of an /api call, unless the query already sets it.</summary>
    public static Uri WithNumericRatings(Uri uri)
    {
        if (!uri.AbsolutePath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
            || HasParameter(uri.Query))
        {
            return uri;
        }

        var builder = new UriBuilder(uri);
        builder.Query = uri.Query.Length > 1 ? uri.Query[1..] + "&" + Parameter : Parameter;
        return builder.Uri;
    }

    // By key, not substring: "someNumericRatings=1" or a value containing the text is not the parameter.
    private static bool HasParameter(string query) =>
        query.TrimStart('?').Split('&').Any(pair => pair.Split('=')[0].Equals("numericRatings", StringComparison.OrdinalIgnoreCase));
}
