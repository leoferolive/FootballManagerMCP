using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using FootballManager.Plugin;
using FootballManager.Plugin.Http;

namespace FootballManager.Tests;

/// <summary>The plugin's own HTTP server, which replaced HttpListener (#255), over real sockets.</summary>
public sealed class BridgeHttpServerTests : IDisposable
{
    private readonly ConcurrentQueue<string> _warnings = new();
    private readonly List<BridgeHttpServer> _servers = [];

    [Fact]
    public async Task The_query_reads_as_it_did_with_http_listener()
    {
        BridgeRequest? seen = null;
        var port = await StartAsync(request =>
        {
            seen = request;
            return Task.FromResult(Reply.Json("{\"nome\":\"João\"}"));
        });

        using var http = new HttpClient();
        using var message = new HttpRequestMessage(HttpMethod.Get,
            $"http://localhost:{port}/get?ctx=A:1&ctx=B:2&text=a+b%2Bc&name=Jo%C3%A3o&Empty=&flag&path=List[Id=5].Name#x");
        message.Headers.Add("X-MCPFM-Token", "secret");
        using var response = await http.SendAsync(message);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType!.ToString());
        Assert.True(response.Headers.ConnectionClose);
        Assert.Equal("{\"nome\":\"João\"}", await response.Content.ReadAsStringAsync());

        Assert.NotNull(seen);
        Assert.Equal("GET", seen.Method);
        Assert.Equal("/get", seen.Path);
        Assert.Equal(["A:1", "B:2"], seen.Query.GetValues("ctx")!);
        Assert.Equal("a b+c", seen.Query["text"]);
        Assert.Equal("João", seen.Query["NAME"]);
        Assert.Equal("", seen.Query["empty"]);
        Assert.Equal("flag", seen.Query[null]);
        Assert.Equal("List[Id=5].Name", seen.Query["path"]);
        Assert.Equal("secret", seen.Headers["x-mcpfm-token"]);
        Assert.True(IPAddress.IsLoopback(seen.Remote!.Address));
    }

    [Fact]
    public async Task A_query_gives_the_same_pairs_and_path_as_http_listener()
    {
        var targets = new[]
        {
            "/get?a=1&a=2&A=3", "/get?a=%26%3D%25&b=x%3Dy=z", "/get?&&a", "/get?a=%E2%9A%BD+b", "/a/../get?x=1", "/%67et?x", "/get?a=1&",
        };

        BridgeRequest? seen = null;
        var port = await StartAsync(request =>
        {
            seen = request;
            return Task.FromResult(Reply.Text(200, ""));
        });

        using var listener = new HttpListener();
        var listenerPort = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{listenerPort}/");
        listener.Start();

        foreach (var target in targets)
        {
            var context = listener.GetContextAsync();
            var old = SendRawAsync(listenerPort, Get(target, listenerPort));
            var expected = (await context.WaitAsync(TimeSpan.FromSeconds(10))).Request;
            var (path, query) = (expected.Url!.AbsolutePath, Pairs(expected.QueryString));
            (await context).Response.Close();
            await old;

            await SendRawAsync(port, Get(target, port));

            Assert.Equal(path, seen!.Path);
            Assert.Equal(query, Pairs(seen.Query));
        }

        static string Get(string target, int port) => $"GET {target} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nConnection: close\r\n\r\n";

        static List<string> Pairs(System.Collections.Specialized.NameValueCollection query) =>
            [.. query.AllKeys.Select(key => $"{key ?? "(null)"}={string.Join('|', query.GetValues(key) ?? [])}")];
    }

    [Fact]
    public async Task A_post_with_a_body_or_an_empty_one_is_answered()
    {
        var port = await StartAsync(request => Task.FromResult(Reply.Text(200, $"{request.Method} {request.Headers["X-MCPFM-Write"]}")));
        using var http = new HttpClient();

        foreach (var body in new[] { 0, 20_000 })
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, $"http://localhost:{port}/set") { Content = new ByteArrayContent(new byte[body]) };
            message.Headers.Add("X-MCPFM-Write", "true");
            message.Headers.ExpectContinue = body > 0;
            using var response = await http.SendAsync(message);
            Assert.Equal("POST true", await response.Content.ReadAsStringAsync());
        }

        // curl -X POST with no data sends no Content-Length.
        Assert.StartsWith("HTTP/1.1 200 OK\r\n", await SendRawAsync(port, $"POST /set HTTP/1.1\r\nHost: localhost:{port}\r\n\r\n"));
    }

    [Fact]
    public async Task A_head_gets_the_length_and_no_body_and_a_big_answer_arrives_whole()
    {
        var body = new string('é', 1_500_000);
        var port = await StartAsync(_ => Task.FromResult(Reply.Text(200, body)));

        var head = await SendRawAsync(port, $"HEAD / HTTP/1.1\r\nHost: localhost:{port}\r\n\r\n");
        Assert.Contains("Content-Length: 3000000\r\n", head);
        Assert.EndsWith("\r\n\r\n", head);

        using var http = new HttpClient();
        Assert.Equal(body, await http.GetStringAsync($"http://127.0.0.1:{port}/"));
    }

    [Theory]
    [InlineData("nonsense\r\n\r\n", 400)]
    [InlineData("GET  / HTTP/1.1\r\nHost: localhost\r\n\r\n", 400)]
    [InlineData("GET http://localhost/ HTTP/1.1\r\nHost: localhost\r\n\r\n", 400)]
    [InlineData("GET / HTTP/2.0\r\nHost: localhost\r\n\r\n", 505)]
    [InlineData("GET / HTTP/1.1\r\n\r\n", 400)]
    [InlineData("GET / HTTP/1.1\r\nHost: localhost\r\nHost: localhost\r\n\r\n", 400)]
    [InlineData("GET / HTTP/1.1\r\nHost: evil.example\r\n\r\n", 400)]
    [InlineData("GET / HTTP/1.1\r\nHost: localhost\r\nBad Name: x\r\n\r\n", 400)]
    [InlineData("GET / HTTP/1.1\r\nHost: localhost\r\nX: a\r\n folded\r\n\r\n", 400)]
    [InlineData("GET / HTTP/1.1\r\nHost: localhost\r\nX: a\nY: b\r\n\r\n", 400)]
    [InlineData("POST / HTTP/1.1\r\nHost: localhost\r\nTransfer-Encoding: chunked\r\n\r\n0\r\n\r\n", 501)]
    [InlineData("POST / HTTP/1.1\r\nHost: localhost\r\nContent-Length: -1\r\n\r\n", 400)]
    [InlineData("POST / HTTP/1.1\r\nHost: localhost\r\nContent-Length: 1\r\nContent-Length: 1\r\n\r\nx", 400)]
    [InlineData("POST / HTTP/1.1\r\nHost: localhost\r\nContent-Length: 99999999999\r\n\r\n", 413)]
    [InlineData("POST / HTTP/1.1\r\nHost: localhost\r\nContent-Length: 5\r\nExpect: magic\r\n\r\n", 417)]
    public async Task A_bad_request_is_refused_without_reaching_the_bridge(string request, int status)
    {
        var reached = false;
        var port = await StartAsync(_ =>
        {
            reached = true;
            return Task.FromResult(Reply.Text(200, "ok"));
        });

        Assert.StartsWith($"HTTP/1.1 {status} ", await SendRawAsync(port, request));
        Assert.False(reached);
    }

    [Fact]
    public async Task Headers_over_the_limit_are_refused_and_a_long_query_under_it_passes()
    {
        var port = await StartAsync(request => Task.FromResult(Reply.Text(200, $"{request.Query["props"]?.Length}")));

        Assert.StartsWith("HTTP/1.1 431 ", await SendRawAsync(port, $"GET /?props={new string('a', 70_000)} HTTP/1.1\r\nHost: localhost\r\n\r\n"));
        Assert.EndsWith("\r\n\r\n40000", await SendRawAsync(port, $"GET /?props={new string('a', 40_000)} HTTP/1.1\r\nHost: localhost\r\n\r\n"));
    }

    [Fact]
    public async Task A_client_too_slow_to_ask_or_to_read_loses_its_connection_only()
    {
        var port = await StartAsync(
            request => Task.FromResult(Reply.Text(200, request.Path == "/big" ? new string('x', 50_000_000) : "ok")),
            new BridgeHttpOptions { MaxConnections = 2, ReadTimeout = TimeSpan.FromMilliseconds(400), WriteTimeout = TimeSpan.FromMilliseconds(400) });

        // Both slots taken: one never ends its request, the other asks and never reads.
        using var silent = await ConnectAsync(port);
        await silent.GetStream().WriteAsync("GET / HTTP/1.1\r\n"u8.ToArray());
        using var deaf = await ConnectAsync(port);
        await deaf.GetStream().WriteAsync("GET /big HTTP/1.1\r\nHost: localhost\r\n\r\n"u8.ToArray());

        Assert.EndsWith("ok", await SendRawAsync(port, "GET / HTTP/1.1\r\nHost: localhost\r\n\r\n"));

        // To the end: a reset instead of a close would throw.
        using var answer = new StreamReader(silent.GetStream());
        var late = await answer.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.StartsWith("HTTP/1.1 408 ", late);
        Assert.EndsWith("The request didn't arrive in time.", late);
    }

    [Fact]
    public async Task A_handler_that_throws_does_not_stop_the_server()
    {
        var port = await StartAsync(request => request.Path == "/boom" ? throw new InvalidOperationException("boom") : Task.FromResult(Reply.Text(200, "ok")));

        Assert.Equal("", await SendRawAsync(port, "GET /boom HTTP/1.1\r\nHost: localhost\r\n\r\n"));
        Assert.EndsWith("ok", await SendRawAsync(port, "GET / HTTP/1.1\r\nHost: localhost\r\n\r\n"));
        Assert.Contains(_warnings, warning => warning.Contains("boom"));
    }

    // What froze the bridge under Proton: a burst of parallel reads, some given up on by the client (#255).
    [Fact]
    public async Task It_still_answers_after_hundreds_of_parallel_cancelled_and_broken_connections()
    {
        var port = await StartAsync(async request =>
        {
            await Task.Delay(int.Parse(request.Query["delay"]!));
            return Reply.Text(200, request.Query["id"] + new string('.', 20_000));
        });

        using var http = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.Zero }) { Timeout = TimeSpan.FromSeconds(60) };

        var answered = Enumerable.Range(0, 400).Select(async id =>
        {
            var body = await http.GetStringAsync($"http://127.0.0.1:{port}/get?id={id}&delay={id % 20}");
            Assert.Equal(id + new string('.', 20_000), body);
        });

        var cancelled = Enumerable.Range(0, 300).Select(async id =>
        {
            using var patience = new CancellationTokenSource(id % 30);

            try
            {
                await http.GetStringAsync($"http://127.0.0.1:{port}/get?id={id}&delay=50", patience.Token);
            }
            catch (OperationCanceledException)
            {
            }
        });

        var broken = Enumerable.Range(0, 200).Select(async id =>
        {
            using var client = await ConnectAsync(port);

            if (id % 3 != 0)
            {
                await client.GetStream().WriteAsync("GET /get?id=1&delay=1 HTTP/1.1\r\nHost: loc"u8.ToArray());
            }

            // Half of them leave with a reset instead of a goodbye.
            client.LingerState = new LingerOption(id % 2 == 0, 0);
        });

        await Task.WhenAll(answered.Concat(cancelled).Concat(broken)).WaitAsync(TimeSpan.FromSeconds(90));

        // The connections the cancelled requests left open mustn't make the next one wait for their ReadTimeout (10 s).
        var next = Stopwatch.StartNew();
        await http.GetStringAsync($"http://127.0.0.1:{port}/get?id=0&delay=0");
        Assert.True(next.Elapsed < TimeSpan.FromSeconds(5), $"The request after the burst took {next.Elapsed}.");

        for (var id = 0; id < 20; id++)
        {
            Assert.StartsWith($"{id}.", await http.GetStringAsync($"http://127.0.0.1:{port}/get?id={id}&delay=0"));
        }
    }

    [Fact]
    public async Task A_port_still_taken_is_tried_again_until_it_is_free()
    {
        var port = FreePort();
        var blocker = new TcpListener(IPAddress.Loopback, port);
        blocker.Start();
        var listening = new TaskCompletionSource();
        Start(port, _ => Task.FromResult(Reply.Text(200, "ok")), new BridgeHttpOptions { BindRetryDelay = TimeSpan.FromMilliseconds(50) }, listening);

        await Task.Delay(200);
        Assert.False(listening.Task.IsCompleted);
        Assert.Single(_warnings);
        blocker.Stop();

        await listening.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.EndsWith("ok", await SendRawAsync(port, "GET / HTTP/1.1\r\nHost: localhost\r\n\r\n"));
    }

    [Fact]
    public async Task A_listening_socket_that_keeps_failing_is_replaced()
    {
        var port = FreePort();
        var listening = new SemaphoreSlim(0);
        var server = new BridgeHttpServer(port, [new IPEndPoint(IPAddress.Loopback, port)], _ => Task.FromResult(Reply.Text(200, "ok")),
            _ => listening.Release(), _warnings.Enqueue,
            new BridgeHttpOptions { RetryDelay = TimeSpan.FromMilliseconds(5), BindRetryDelay = TimeSpan.FromMilliseconds(5) });
        _servers.Add(server);
        server.Start();
        Assert.True(await listening.WaitAsync(TimeSpan.FromSeconds(10)));

        // Broken from inside, as nothing outside the server can do it: every accept fails from here on.
        var sockets = (ConcurrentDictionary<Socket, byte>)typeof(BridgeHttpServer)
            .GetField("_sockets", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server)!;
        Assert.Single(sockets).Key.Dispose();

        Assert.True(await listening.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.EndsWith("ok", await SendRawAsync(port, "GET / HTTP/1.1\r\nHost: localhost\r\n\r\n"));
        Assert.Single(_warnings);
    }

    [Fact]
    public async Task Dispose_frees_the_port_and_closes_the_open_connections()
    {
        var port = await StartAsync(_ => Task.FromResult(Reply.Text(200, "ok")));
        using var idle = await ConnectAsync(port);
        await Task.Delay(100);

        _servers.Single().Dispose();

        try
        {
            Assert.Equal(0, await idle.GetStream().ReadAsync(new byte[1]).AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        }
        catch (IOException)
        {
            // Closed with a reset: closed all the same.
        }

        await Assert.ThrowsAsync<SocketException>(() => ConnectAsync(port));
    }

    public void Dispose()
    {
        foreach (var server in _servers)
        {
            server.Dispose();
        }
    }

    private async Task<int> StartAsync(Func<BridgeRequest, Task<Reply>> handler, BridgeHttpOptions? options = null)
    {
        var port = FreePort();
        var listening = new TaskCompletionSource();
        Start(port, handler, options, listening);
        await listening.Task.WaitAsync(TimeSpan.FromSeconds(10));
        return port;
    }

    private void Start(int port, Func<BridgeRequest, Task<Reply>> handler, BridgeHttpOptions? options, TaskCompletionSource listening)
    {
        var server = new BridgeHttpServer(port, [new IPEndPoint(IPAddress.Loopback, port)], handler, _ => listening.TrySetResult(), _warnings.Enqueue, options);
        _servers.Add(server);
        server.Start();
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private static async Task<TcpClient> ConnectAsync(int port)
    {
        var client = new TcpClient(AddressFamily.InterNetwork);

        try
        {
            await client.ConnectAsync(IPAddress.Loopback, port);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static async Task<string> SendRawAsync(int port, string request)
    {
        using var client = await ConnectAsync(port);
        await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(request));
        using var reader = new StreamReader(client.GetStream());
        return await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));
    }
}
