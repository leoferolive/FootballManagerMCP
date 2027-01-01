namespace FootballManager.Plugin.Http;

internal sealed record BridgeHttpOptions
{
    // The request line and the headers together. The queries the API sends are the long part (props=, field=, data=).
    public int MaxHeadBytes { get; init; } = 64 * 1024;

    public int MaxBodyBytes { get; init; } = 64 * 1024;

    // Connections served at the same time. Over it the server stops accepting, so the rest wait in the system's queue
    // instead of being refused; the timeouts below guarantee that slots come back. High on purpose: a request HttpClient
    // gives up on can leave behind a connection that never asks anything, holding its slot for the whole ReadTimeout, and
    // with 128 a burst of cancelled reads made the next request wait for it. A waiting connection costs next to nothing.
    public int MaxConnections { get; init; } = 1024;

    // For the whole request to arrive, however slowly its bytes come.
    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(10);

    // For each piece of the answer to leave: a client that stops reading is dropped, a slow network isn't.
    public TimeSpan WriteTimeout { get; init; } = TimeSpan.FromSeconds(15);

    // For the client to close its side once it has been answered.
    public TimeSpan CloseTimeout { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMilliseconds(200);

    public TimeSpan BindRetryDelay { get; init; } = TimeSpan.FromSeconds(3);

    public TimeSpan LogInterval { get; init; } = TimeSpan.FromSeconds(30);
}
