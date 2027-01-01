using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace FootballManager.Plugin.Http;

// A minimal HTTP/1.1 server on plain sockets: one request per connection, answered and closed. It replaces HttpListener,
// which sits on http.sys: Wine's (Proton, the Steam Deck) can stop accepting connections for good while the game runs on,
// and only restarting the game brings it back (#255; #223 for its slow keep-alive reads).
//
// Nothing here knows about the game, so it is also compiled into the test project. It never runs on the main thread.
//
// Every wait on a socket is bounded with WaitAsync and then the socket is closed, rather than trusting the cancellation
// of the operation itself.
internal sealed class BridgeHttpServer(
    int port,
    IReadOnlyList<IPEndPoint> endpoints,
    Func<BridgeRequest, Task<Reply>> handler,
    Action<IPEndPoint> onListening,
    Action<string> logWarning,
    BridgeHttpOptions? options = null) : IDisposable
{
    private const int Backlog = 512;
    private const int WriteChunkBytes = 64 * 1024;

    // Failed accepts in a row before the listening socket itself is replaced.
    private const int MaxAcceptFailures = 10;

    private readonly BridgeHttpOptions _options = options ?? new BridgeHttpOptions();
    private readonly SemaphoreSlim _slots = new((options ?? new BridgeHttpOptions()).MaxConnections);
    private readonly ConcurrentDictionary<Socket, byte> _sockets = new();
    private readonly CancellationTokenSource _stopping = new();
    private long _lastWarningTicks;

    public void Start()
    {
        foreach (var endpoint in endpoints)
        {
            _ = Task.Run(() => ListenAsync(endpoint));
        }
    }

    public void Dispose()
    {
        _stopping.Cancel();

        foreach (var socket in _sockets.Keys)
        {
            socket.Dispose();
        }
    }

    // Never ends while the server runs: a port still taken (the game just restarted) is tried again, and a listening
    // socket that keeps failing is replaced.
    private async Task ListenAsync(IPEndPoint endpoint)
    {
        while (!_stopping.IsCancellationRequested)
        {
            var delay = _options.RetryDelay;

            try
            {
                using var listener = Open(endpoint);

                try
                {
                    onListening((IPEndPoint)listener.LocalEndPoint!);
                    await AcceptAsync(listener);
                }
                finally
                {
                    _sockets.TryRemove(listener, out _);
                }
            }
            catch (Exception) when (_stopping.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.AddressFamilyNotSupported or SocketError.AddressNotAvailable)
            {
                // No IPv6 on this machine: the other address serves everyone.
                logWarning($"Not listening on {endpoint}: {exception.Message}");
                return;
            }
            catch (Exception exception)
            {
                Warn($"Listening on {endpoint} failed, trying again: {exception.Message}");
                delay = _options.BindRetryDelay;
            }

            await Task.Delay(delay);
        }
    }

    private Socket Open(IPEndPoint endpoint)
    {
        var listener = new Socket(endpoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp);

        try
        {
            if (OperatingSystem.IsWindows())
            {
                // Without it another program could bind the same port and take the requests, token included.
                listener.ExclusiveAddressUse = true;
            }

            listener.Bind(endpoint);
            listener.Listen(Backlog);
            Track(listener);
            return listener;
        }
        catch
        {
            listener.Dispose();
            throw;
        }
    }

    private async Task AcceptAsync(Socket listener)
    {
        var failures = 0;
        var gone = 0;

        while (true)
        {
            await _slots.WaitAsync(_stopping.Token);
            Socket client;

            try
            {
                client = await listener.AcceptAsync();
                failures = 0;
                gone = 0;
            }
            catch (SocketException exception) when (IsClientGone(exception) && ++gone <= Backlog)
            {
                // It left while waiting in the queue, which a burst of cancelled requests does a lot under Wine. On to
                // the next one at once; more in a row than the queue holds is a broken listening socket.
                _slots.Release();
                continue;
            }
            catch (Exception exception)
            {
                _slots.Release();

                // One bad connection mustn't stop the bridge: keep listening.
                if (_stopping.IsCancellationRequested || ++failures >= MaxAcceptFailures)
                {
                    throw;
                }

                Warn($"Accepting a request failed: {exception.Message}");
                await Task.Delay(_options.RetryDelay);
                continue;
            }

            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private static bool IsClientGone(SocketException exception)
    {
        return exception.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.NotConnected;
    }

    private async Task ServeAsync(Socket client)
    {
        try
        {
            Track(client);
            client.NoDelay = true;
            using var stream = new NetworkStream(client);
            await AnswerAsync(stream, client.RemoteEndPoint as IPEndPoint);
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException or TimeoutException)
        {
            // The client left, or stopped reading, before it had the whole answer: nothing to send it to.
        }
        catch (Exception exception)
        {
            Warn($"Answering a request failed: {exception}");
        }
        finally
        {
            _sockets.TryRemove(client, out _);
            client.Dispose();
            _slots.Release();
        }
    }

    private async Task AnswerAsync(NetworkStream stream, IPEndPoint? remote)
    {
        BridgeRequest? request = null;
        Reply reply;
        var reading = HttpRequestReader.ReadAsync(stream, remote, _options);

        try
        {
            request = await Within(reading, _options.ReadTimeout);

            if (request is null)
            {
                return;
            }

            reply = BridgeAddresses.IsAllowedHost(request.Headers["Host"]!, port)
                ? await handler(request)
                : Reply.Text(400, $"The bridge only answers requests addressed to localhost:{port} (the Host header).");
        }
        catch (RequestRefusedException exception)
        {
            reply = Reply.Text(exception.Status, exception.Message);
        }
        catch (TimeoutException) when (request is null)
        {
            await SendAsync(stream, Reply.Text(408, "The request didn't arrive in time."), withBody: true);
            stream.Socket.Shutdown(SocketShutdown.Send);

            // The read is still going: it is what drains this connection. Closing under it would reset the client.
            try
            {
                await Within(reading, _options.CloseTimeout);
            }
            catch (RequestRefusedException)
            {
            }

            return;
        }

        await SendAsync(stream, reply, withBody: request?.Method != "HEAD");

        // Say there is no more, then let the client close first: closing with bytes of its request unread would reset
        // the connection and could cost it the end of the answer.
        stream.Socket.Shutdown(SocketShutdown.Send);
        await Within(DrainAsync(stream), _options.CloseTimeout);
    }

    private async Task SendAsync(NetworkStream stream, Reply reply, bool withBody)
    {
        var body = Encoding.UTF8.GetBytes(reply.Body);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {reply.Status} {ReasonPhrase(reply.Status)}\r\n"
            + $"Date: {DateTime.UtcNow.ToString("r", CultureInfo.InvariantCulture)}\r\n"
            + $"Content-Type: {reply.ContentType}\r\n"
            + $"Content-Length: {body.Length}\r\n"
            + "Connection: close\r\n\r\n");

        await Within(stream.WriteAsync(head).AsTask(), _options.WriteTimeout);

        for (var sent = 0; withBody && sent < body.Length; sent += WriteChunkBytes)
        {
            var chunk = body.AsMemory(sent, Math.Min(WriteChunkBytes, body.Length - sent));
            await Within(stream.WriteAsync(chunk).AsTask(), _options.WriteTimeout);
        }
    }

    private static async Task<bool> DrainAsync(NetworkStream stream)
    {
        var buffer = new byte[4096];

        while (await stream.ReadAsync(buffer) > 0)
        {
        }

        return true;
    }

    // An operation left behind ends when its socket is closed: its error is of no interest to anyone.
    private static async Task<T> Within<T>(Task<T> operation, TimeSpan timeout)
    {
        await Within((Task)operation, timeout);
        return await operation;
    }

    private static async Task Within(Task operation, TimeSpan timeout)
    {
        try
        {
            await operation.WaitAsync(timeout);
        }
        catch (TimeoutException)
        {
            _ = operation.ContinueWith(task => _ = task.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            throw;
        }
    }

    // Dispose closes what is tracked; a socket that arrives while it runs closes itself.
    private void Track(Socket socket)
    {
        _sockets[socket] = 0;

        if (_stopping.IsCancellationRequested)
        {
            socket.Dispose();
        }
    }

    // At most one line per interval, so a failure that repeats can't flood the log.
    private void Warn(string message)
    {
        var now = Environment.TickCount64;
        var last = Interlocked.Read(ref _lastWarningTicks);

        if ((last == 0 || now - last >= _options.LogInterval.TotalMilliseconds)
            && Interlocked.CompareExchange(ref _lastWarningTicks, now, last) == last)
        {
            logWarning(message);
        }
    }

    private static string ReasonPhrase(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        408 => "Request Timeout",
        413 => "Content Too Large",
        417 => "Expectation Failed",
        431 => "Request Header Fields Too Large",
        500 => "Internal Server Error",
        501 => "Not Implemented",
        504 => "Gateway Timeout",
        505 => "HTTP Version Not Supported",
        _ => "Status",
    };
}
