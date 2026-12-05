using System.Net;
using McpServer;
using McpServer.Autostart;

namespace FootballManager.Tests;

public class ApiLauncherTests
{
    private static readonly Uri Url = new("http://localhost:5171");

    private static readonly ApiLaunchCommand Command =
        new(@"C:\mcpfm\Api\FootballManager.Api.exe", ["--urls", "http://localhost:5171"], @"C:\mcpfm\Api", TimeSpan.FromSeconds(2), "fake API");

    private static ApiLauncher Launcher(FakeApi api, FakeLock startLock, bool enabled = true, Func<ApiLaunchCommand>? resolve = null, Uri? url = null) =>
        new(new ApiAutostartOptions(enabled, null), url ?? Url, api, startLock, api, resolve ?? (() => Command), _ => { })
        {
            PollInterval = TimeSpan.FromMilliseconds(5),
            FailureCooldown = TimeSpan.FromMilliseconds(200)
        };

    [Fact]
    public async Task A_healthy_API_is_left_alone()
    {
        var api = new FakeApi { Healthy = true };

        var result = await Launcher(api, new FakeLock()).EnsureRunningAsync(CancellationToken.None);

        Assert.Equal(ApiLaunchOutcome.AlreadyRunning, result.Outcome);
        Assert.Empty(api.Started);
    }

    [Fact]
    public async Task An_unhealthy_API_is_started_once_with_the_command_and_waited_for()
    {
        var api = new FakeApi { HealthyAfterStart = true };

        var result = await Launcher(api, new FakeLock()).EnsureRunningAsync(CancellationToken.None);

        Assert.Equal(ApiLaunchOutcome.Started, result.Outcome);
        Assert.Equal([Command], api.Started);
    }

    [Fact]
    public async Task With_auto_start_off_nothing_is_started()
    {
        var api = new FakeApi { HealthyAfterStart = true };

        var result = await Launcher(api, new FakeLock(), enabled: false).EnsureRunningAsync(CancellationToken.None);

        Assert.False(result.Running);
        Assert.Contains("MCPFM_API_AUTOSTART", result.Reason);
        Assert.Empty(api.Started);
    }

    [Fact]
    public async Task Two_MCP_servers_starting_together_start_the_API_once()
    {
        // Two launchers (two processes) share the API, the lock and nothing else.
        var api = new FakeApi { HealthyAfterStart = true, StartDelay = TimeSpan.FromMilliseconds(100) };
        var startLock = new FakeLock();

        var results = await Task.WhenAll(
            Launcher(api, startLock).EnsureRunningAsync(CancellationToken.None),
            Launcher(api, startLock).EnsureRunningAsync(CancellationToken.None));

        Assert.Single(api.Started);
        Assert.All(results, r => Assert.True(r.Running));
        Assert.Contains(results, r => r.Outcome == ApiLaunchOutcome.Started);
        Assert.Contains(results, r => r.Outcome == ApiLaunchOutcome.AlreadyRunning);
    }

    [Fact]
    public async Task Parallel_calls_in_one_server_start_the_API_once()
    {
        var api = new FakeApi { HealthyAfterStart = true, StartDelay = TimeSpan.FromMilliseconds(50) };
        var launcher = Launcher(api, new FakeLock());

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => launcher.EnsureRunningAsync(CancellationToken.None)));

        Assert.Single(api.Started);
    }

    [Fact]
    public async Task A_start_that_throws_fails_with_the_reason_and_is_not_retried_during_the_cooldown()
    {
        var api = new FakeApi { StartThrows = new InvalidOperationException("boom") };
        var launcher = Launcher(api, new FakeLock());

        var first = await launcher.EnsureRunningAsync(CancellationToken.None);
        var second = await launcher.EnsureRunningAsync(CancellationToken.None);

        Assert.False(first.Running);
        Assert.Contains("boom", first.Reason);
        Assert.Equal(first, second);
        Assert.Equal(1, api.StartCalls);

        await Task.Delay(300);
        await launcher.EnsureRunningAsync(CancellationToken.None);
        Assert.Equal(2, api.StartCalls);
    }

    [Fact]
    public async Task A_process_that_exits_before_answering_fails_and_names_the_log()
    {
        var api = new FakeApi { ExitsImmediately = true };

        var result = await Launcher(api, new FakeLock()).EnsureRunningAsync(CancellationToken.None);

        Assert.False(result.Running);
        Assert.Contains("exited before answering", result.Reason);
        Assert.Contains("api-test.log", result.Reason);
    }

    [Fact]
    public async Task A_process_that_never_answers_fails_after_the_startup_timeout()
    {
        var api = new FakeApi();
        var command = Command with { StartupTimeout = TimeSpan.FromMilliseconds(100) };

        var result = await Launcher(api, new FakeLock(), resolve: () => command).EnsureRunningAsync(CancellationToken.None);

        Assert.False(result.Running);
        Assert.Contains("didn't answer", result.Reason);
    }

    [Fact]
    public async Task A_lock_that_stays_taken_fails_without_starting()
    {
        var api = new FakeApi { HealthyAfterStart = true };

        var result = await Launcher(api, new FakeLock { Unavailable = true }).EnsureRunningAsync(CancellationToken.None);

        Assert.False(result.Running);
        Assert.Contains("Another MCP server", result.Reason);
        Assert.Empty(api.Started);
    }

    [Fact]
    public async Task An_unresolvable_command_fails_with_its_message()
    {
        var api = new FakeApi();

        var result = await Launcher(api, new FakeLock(), resolve: () => throw new InvalidOperationException("no exe")).EnsureRunningAsync(CancellationToken.None);

        Assert.False(result.Running);
        Assert.Equal("no exe", result.Reason);
        Assert.Empty(api.Started);
    }

    [Fact]
    public async Task An_API_on_another_machine_is_never_started()
    {
        var api = new FakeApi { HealthyAfterStart = true };

        var result = await Launcher(api, new FakeLock(), url: new Uri("http://fm.example:5120")).EnsureRunningAsync(CancellationToken.None);

        Assert.False(result.Running);
        Assert.Contains("isn't this machine", result.Reason);
        Assert.Empty(api.Started);
    }

    // The handler: the retry.

    [Fact]
    public async Task The_handler_starts_the_API_and_sends_the_request_again()
    {
        var api = new FakeApi { HealthyAfterStart = true };
        var inner = new ReviveOnStartHandler(api);
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler(Launcher(api, new FakeLock())) { InnerHandler = inner });

        using var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost:5171/api/v1/squad"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(api.Started);
        Assert.Equal(2, inner.Attempts);
    }

    [Fact]
    public async Task The_handler_also_repeats_a_write_that_was_refused_before_it_was_sent()
    {
        var api = new FakeApi { HealthyAfterStart = true };
        var inner = new ReviveOnStartHandler(api);
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler(Launcher(api, new FakeLock())) { InnerHandler = inner });

        using var response = await invoker.SendAsync(
            new HttpRequestMessage(HttpMethod.Post, "http://localhost:5171/api/v1/tactics") { Content = new StringContent("{}") }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, inner.Attempts);
    }

    [Fact]
    public async Task The_handler_keeps_the_503_with_the_reason_when_the_start_fails()
    {
        var api = new FakeApi { StartThrows = new InvalidOperationException("boom") };
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler(Launcher(api, new FakeLock())) { InnerHandler = new RefusingHandler() });

        using var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost:5171/api/v1/squad"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("isn't answering on http://localhost:5171", body);
        Assert.Contains("boom", body);
    }

    [Fact]
    public async Task The_handler_does_not_start_anything_when_auto_start_is_off_and_says_how_to_turn_it_on()
    {
        var api = new FakeApi { HealthyAfterStart = true };
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler(Launcher(api, new FakeLock(), enabled: false)) { InnerHandler = new RefusingHandler() });

        using var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost:5171/api/v1/squad"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("MCPFM_API_AUTOSTART=true", await response.Content.ReadAsStringAsync());
        Assert.Empty(api.Started);
    }

    [Fact]
    public async Task A_connection_that_dropped_after_sending_is_not_a_reason_to_start_or_repeat()
    {
        var api = new FakeApi { HealthyAfterStart = true };
        var inner = new ThrowingHandler(new HttpRequestException(HttpRequestError.Unknown, "reset"));
        using var invoker = new HttpMessageInvoker(new ApiUnreachableHandler(Launcher(api, new FakeLock())) { InnerHandler = inner });

        using var response = await invoker.SendAsync(
            new HttpRequestMessage(HttpMethod.Post, "http://localhost:5171/api/v1/tactics") { Content = new StringContent("{}") }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, inner.Attempts);
        Assert.Empty(api.Started);
    }

    // Options, path resolution, version check, command line, the real lock.

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("false", false)]
    [InlineData("TRUE", true)]
    [InlineData(" 1 ", true)]
    [InlineData("on", true)]
    public void Auto_start_is_off_unless_asked_for(string? value, bool expected)
    {
        Assert.Equal(expected, ApiAutostartOptions.Resolve(value, null).Enabled);
    }

    [Fact]
    public void A_value_that_is_not_a_boolean_is_refused_naming_the_setting()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => ApiAutostartOptions.Resolve("maybe", null));
        Assert.Contains("MCPFM_API_AUTOSTART", exception.Message);
    }

    // Paths are built from the temp folder so that the same tests run where the separator isn't a backslash.
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "mcpfm-resolver-tests");
    private static string P(params string[] parts) => Path.Combine([Root, .. parts]);
    private static string? FakeDotnet() => P("dotnet", "dotnet.exe");

    [Fact]
    public void The_published_layout_is_found_next_to_the_MCP_server_folder_with_the_port_from_the_URL()
    {
        var exe = P("mcpfm", "Api", "FootballManager.Api.exe");

        var command = ApiCommandResolver.Resolve(null, P("mcpfm", "McpServer") + Path.DirectorySeparatorChar, Url, p => p == exe, _ => false, FakeDotnet, out var error);

        Assert.Null(error);
        Assert.NotNull(command);
        Assert.Equal(exe, command.FileName);
        Assert.Equal(["--urls", "http://localhost:5171"], command.Arguments);
        Assert.Equal(P("mcpfm", "Api"), command.WorkingDirectory);
    }

    [Fact]
    public void A_configured_path_wins_and_a_folder_means_the_exe_inside_it()
    {
        var folder = P("apps", "fm");
        var exe = Path.Combine(folder, "FootballManager.Api.exe");

        var command = ApiCommandResolver.Resolve(folder, P("mcpfm", "McpServer"), Url, p => p == exe, p => p == folder, FakeDotnet, out _);

        Assert.Equal(exe, command!.FileName);
    }

    [Fact]
    public void A_configured_path_that_does_not_exist_is_an_error_naming_the_setting()
    {
        var command = ApiCommandResolver.Resolve(P("nope", "Api.exe"), P("mcpfm", "McpServer"), Url, _ => false, _ => false, FakeDotnet, out var error);

        Assert.Null(command);
        Assert.Contains("MCPFM_API_PATH", error);
    }

    [Fact]
    public void A_configured_dll_runs_with_the_resolved_dotnet_not_a_bare_name()
    {
        var dll = P("fm", "FootballManager.Api.dll");

        var command = ApiCommandResolver.Resolve(dll, P("x"), Url, _ => true, _ => false, FakeDotnet, out _);

        Assert.Equal(FakeDotnet(), command!.FileName);
        Assert.Equal([dll, "--urls", "http://localhost:5171"], command.Arguments);
    }

    [Fact]
    public void Running_from_source_finds_the_project_by_walking_up_and_uses_dotnet_run()
    {
        var project = P("repo", "src", "FootballManager", "FootballManager.Api", "FootballManager.Api.csproj");

        var command = ApiCommandResolver.Resolve(null, P("repo", "src", "McpServer", "bin", "Debug", "net10.0") + Path.DirectorySeparatorChar, Url, p => p == project, _ => false, FakeDotnet, out _);

        Assert.Equal(FakeDotnet(), command!.FileName);
        Assert.Equal(["run", "--project", project, "--no-launch-profile", "--", "--urls", "http://localhost:5171"], command.Arguments);
        Assert.True(command.StartupTimeout > TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void Without_a_dotnet_to_run_a_dll_or_project_is_an_error_not_a_PATH_lookup()
    {
        var command = ApiCommandResolver.Resolve(P("fm", "FootballManager.Api.dll"), P("x"), Url, _ => true, _ => false, () => null, out var error);

        Assert.Null(command);
        Assert.Contains("dotnet", error);
    }

    [Fact]
    public void Dotnet_is_found_from_DOTNET_HOST_PATH_the_host_or_the_PATH_but_never_a_relative_PATH_entry()
    {
        var host = P("sdk", "dotnet.exe");
        var onPath = P("bin", DotnetLocator.ExecutableName);
        var relative = Path.Combine("planted", "dotnet.exe");

        Assert.Equal(host, DotnetLocator.Find(host, null, "", _ => true));
        Assert.Equal(host, DotnetLocator.Find(null, host, "", _ => true));
        Assert.Equal(onPath, DotnetLocator.Find(null, P("x", "McpServer.exe"), string.Join(Path.PathSeparator, "planted", P("bin")), p => p == onPath || p == relative));
        Assert.Null(DotnetLocator.Find(null, P("x", "McpServer.exe"), "planted", _ => true));
    }

    [Fact]
    public void With_nothing_found_the_error_names_the_setting()
    {
        var command = ApiCommandResolver.Resolve(null, P("somewhere", "McpServer"), Url, _ => false, _ => false, FakeDotnet, out var error);

        Assert.Null(command);
        Assert.Contains("MCPFM_API_PATH", error);
    }

    [Fact]
    public void The_version_check_warns_for_a_different_or_missing_version_and_not_for_a_match_or_a_stopped_API()
    {
        Assert.Null(ApiVersionCheck.Warning(new ApiHealth(true, "1.0.0"), "1.0.0"));
        Assert.Null(ApiVersionCheck.Warning(new ApiHealth(false, null), "1.0.0"));
        Assert.Contains("0.9.0", ApiVersionCheck.Warning(new ApiHealth(true, "0.9.0"), "1.0.0"));
        Assert.Contains("older", ApiVersionCheck.Warning(new ApiHealth(true, null), "1.0.0"));
    }

    [Fact]
    public void The_command_line_quotes_what_needs_it()
    {
        var command = Command with { FileName = @"C:\Program Files\x\Api.exe", Arguments = ["--urls", "http://localhost:5171", "a \"b\"", @"C:\dir with space\"] };

        Assert.Equal(
            "\"C:\\Program Files\\x\\Api.exe\" --urls http://localhost:5171 \"a \\\"b\\\"\" \"C:\\dir with space\\\\\"",
            DetachedProcessStarter.BuildCommandLine(command));
    }

    [Fact]
    public void Off_Windows_the_shell_gets_the_log_path_then_the_command()
    {
        Assert.Equal(
            ["-c", DetachedProcessStarter.PortableLauncherScript, "mcpfm-api", "/logs/api.log", Command.FileName, "--urls", "http://localhost:5171"],
            DetachedProcessStarter.BuildPortableArguments(Command, "/logs/api.log"));
    }

    [Fact]
    public async Task Off_Windows_the_output_keeps_reaching_the_log_after_the_handle_is_disposed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;   // Windows uses CreateProcess with the log file as the handles; covered by the manual test
        }

        var directory = Path.Combine(Path.GetTempPath(), "mcpfm-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var command = new ApiLaunchCommand("/bin/sh", ["-c", "echo first; sleep 0.5; echo second >&2"], Path.GetTempPath(), TimeSpan.FromSeconds(2), "fake");
            string logPath;
            using (var process = new DetachedProcessStarter(directory).Start(command))
            {
                logPath = process.LogPath!;
            }

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            var text = "";
            while (DateTime.UtcNow < deadline)
            {
                text = File.Exists(logPath) ? await File.ReadAllTextAsync(logPath) : "";
                if (text.Contains("second"))
                {
                    break;
                }

                await Task.Delay(50);
            }

            Assert.Contains("first", text);
            Assert.Contains("second", text);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task The_named_mutex_lets_one_holder_in_at_a_time()
    {
        var name = @"Local\MCPFM.Tests." + Guid.NewGuid().ToString("N");
        var first = new NamedMutexStartLock(name);
        var second = new NamedMutexStartLock(name);

        var held = await first.AcquireAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.NotNull(held);

        Assert.Null(await second.AcquireAsync(TimeSpan.FromMilliseconds(100), CancellationToken.None));

        await held.DisposeAsync();
        var next = await second.AcquireAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.NotNull(next);
        await next.DisposeAsync();
    }

    [Fact]
    public void The_lock_name_has_the_session_prefix_and_the_port()
    {
        Assert.Equal(@"Local\MCPFM.ApiLauncher.5171", NamedMutexStartLock.NameFor(Url));
    }

    private sealed class FakeLock : IApiStartLock
    {
        private readonly SemaphoreSlim _gate = new(1, 1);

        public bool Unavailable { get; init; }

        public async Task<IAsyncDisposable?> AcquireAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            if (Unavailable || !await _gate.WaitAsync(timeout, cancellationToken))
            {
                return null;
            }

            return new Lease(_gate);
        }

        private sealed class Lease(SemaphoreSlim gate) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                gate.Release();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class FakeApi : IApiHealthProbe, IApiProcessStarter
    {
        private int _startCalls;

        public bool Healthy { get; set; }

        public bool HealthyAfterStart { get; init; }

        public bool ExitsImmediately { get; init; }

        public Exception? StartThrows { get; init; }

        public TimeSpan StartDelay { get; init; }

        public List<ApiLaunchCommand> Started { get; } = [];

        public int StartCalls => Volatile.Read(ref _startCalls);

        public Task<ApiHealth> CheckAsync(CancellationToken cancellationToken) => Task.FromResult(new ApiHealth(Healthy, "1.0.0"));

        public IStartedApiProcess Start(ApiLaunchCommand command)
        {
            Interlocked.Increment(ref _startCalls);
            if (StartThrows is not null)
            {
                throw StartThrows;
            }

            lock (Started)
            {
                Started.Add(command);
            }

            if (HealthyAfterStart)
            {
                // The API takes a moment to bind its port.
                _ = Task.Delay(StartDelay).ContinueWith(_ => Healthy = true);
            }

            return new FakeProcess(ExitsImmediately);
        }
    }

    private sealed class FakeProcess(bool exited) : IStartedApiProcess
    {
        public int Id => 4242;

        public bool HasExited => exited;

        public string? LogPath => @"C:\logs\api-test.log";

        public void Dispose()
        {
        }
    }

    private sealed class ReviveOnStartHandler(FakeApi api) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Attempts++;
            if (!api.Healthy)
            {
                throw new HttpRequestException(HttpRequestError.ConnectionError, "refused");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        }
    }

    private sealed class ThrowingHandler(HttpRequestException exception) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Attempts++;
            throw exception;
        }
    }
}
