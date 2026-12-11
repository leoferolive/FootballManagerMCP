using System.Reflection;
using System.Text.RegularExpressions;
using FootballManager.Plugin.Writes;

namespace FootballManager.Tests;

// Issue #89: a write is re-checked at the exact moment it mutates the game (WriteLatch.Verify). The latch itself holds
// game bindings (IL2CPP types), so CI can't run it; what it decides is WriteRules.LatchRefusal (compiled into this
// project), and that every writer calls Verify right before its mutation is pinned by reading the plugin's sources.
public class WriteLatchDecisionTests
{
    private const string Day = "2028-07-11";
    private static readonly WriteRules.FixtureDay NoMatchToday = new("2028-07-20", false);

    // What the guard let through at acquire time, replayed through the latch's decision with what the game holds at write time.
    private static string? AtWriteTime(
        string? state, bool? live, string? date, string? expectDate = Day, bool duringUnanswered = false, bool noFixture = false)
    {
        return WriteRules.LatchRefusal(state, live, expectDate, date, duringUnanswered, noFixture, null);
    }

    [Fact]
    public void Nothing_changed_between_the_guard_and_the_write_goes_ahead()
    {
        Assert.True(WriteRules.Evaluate(true, "Tactics", false, false).Allowed);
        Assert.Null(AtWriteTime("Tactics", false, Day));
    }

    [Theory]
    [InlineData("Processing")]
    [InlineData("Saving")]
    [InlineData("Match")]
    [InlineData("MatchLoading")]
    [InlineData("SomethingTheGameAddedLater")]
    public void A_Continue_clicked_after_the_guard_refuses_the_write(string stateNow)
    {
        Assert.True(WriteRules.Evaluate(true, "CanContinue", false, false).Allowed);

        var reason = AtWriteTime(stateNow, false, Day);

        Assert.NotNull(reason);
        Assert.Contains("nothing was written", reason);
    }

    [Fact]
    public void A_match_that_started_after_the_guard_refuses_the_write()
    {
        Assert.True(WriteRules.Evaluate(true, "CanContinue", false, false).Allowed);
        Assert.Contains("match", AtWriteTime("CanContinue", true, Day), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_date_that_moved_since_the_write_began_refuses_it()
    {
        var reason = AtWriteTime("CanContinue", false, "2028-07-12");

        Assert.NotNull(reason);
        Assert.Contains("2028-07-12", reason);
    }

    [Fact]
    public void Bindings_the_game_never_answered_fail_closed()
    {
        Assert.NotNull(AtWriteTime(null, false, Day));
        Assert.NotNull(AtWriteTime("CanContinue", false, null));
        Assert.NotNull(AtWriteTime("CanContinue", null, Day));
        Assert.NotNull(AtWriteTime("Processing", null, Day, duringUnanswered: true));
    }

    [Fact]
    public void Without_an_expected_date_only_the_state_and_the_match_are_rechecked()
    {
        Assert.Null(AtWriteTime("Tactics", false, "2028-07-12", expectDate: null));
        Assert.NotNull(AtWriteTime("Processing", false, "2028-07-12", expectDate: null));
    }

    // /continue (the ContinueRule) adds its own refusals at the exact moment of the press.
    [Fact]
    public void A_continue_press_is_refused_when_the_state_moved_from_the_one_the_caller_saw()
    {
        string? Press(string? state, string? expect, string? date = Day) =>
            WriteRules.LatchRefusal(state, false, Day, date, false, false, (expect, NoMatchToday, NoMatchToday));

        Assert.Null(Press("CanContinue", "CanContinue"));
        Assert.Contains("moved on", Press("Tactics", "CanContinue"));
        Assert.NotNull(Press("Processing", "CanContinue"));
        Assert.NotNull(Press("CanContinue", "CanContinue", "2028-07-12"));
    }

    [Fact]
    public void A_continue_press_is_refused_when_a_match_begins_that_day_or_the_state_is_pre_match()
    {
        var today = new WriteRules.FixtureDay(Day, false);

        Assert.NotNull(WriteRules.LatchRefusal("CanContinue", false, Day, Day, false, false, (null, today, NoMatchToday)));
        Assert.NotNull(WriteRules.LatchRefusal("CanContinue", false, Day, Day, false, false, (null, NoMatchToday, today)));
        Assert.NotNull(WriteRules.LatchRefusal("CanContinue", true, Day, Day, false, false, (null, NoMatchToday, NoMatchToday)));

        foreach (var state in WriteRules.PreMatchStates)
        {
            Assert.NotNull(WriteRules.LatchRefusal(state, false, Day, Day, false, false, (null, NoMatchToday, NoMatchToday)));
        }
    }

    [Fact]
    public void Without_a_continue_rule_the_continue_refusals_do_not_apply()
    {
        var today = new WriteRules.FixtureDay(Day, false);

        // A match-day CanContinue is fine for an edit (only /continue itself must not enter the match).
        Assert.Null(WriteRules.LatchRefusal("CanContinue", false, Day, Day, false, false, null));
        Assert.NotNull(WriteRules.LatchRefusal("CanContinue", false, Day, Day, false, false, (null, today, NoMatchToday)));
    }
}

public class WriteLatchCallSiteTests
{
    private static readonly string PluginRoot = FindPluginRoot();

    private static string FindPluginRoot()
    {
        // The repo root is stamped into the test assembly at build (see the csproj); the binaries may sit outside the repo.
        var root = typeof(WriteLatchCallSiteTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "RepoRoot").Value
            ?? throw new InvalidOperationException("RepoRoot metadata missing");

        return Path.Combine(root, "src", "Plugin", "FootballManager.Plugin");
    }

    private static string[] Lines(string relative) => File.ReadAllLines(Path.Combine(PluginRoot, relative));

    // The statement that changes the game in each latched writer.
    public static TheoryData<string, string> Writers => new()
    {
        { "Writes/PropertyWriter.cs", "request.Write(" },
        { "Writes/EventSender.cs", ".SendEvent(" },
        { "Writes/NativeEventSender.cs", ".SendEvent(" },
        { "Writes/LineupMover.cs", ".SendEvent(" },
        { "Writes/LineupPicker.cs", ".SendEvent(" },
        { "Writes/MessageCard.cs", ".SendEvent(" },
        { "Session/ContinueButton.cs", ".SendEvent(" }
    };

    [Theory]
    [MemberData(nameof(Writers))]
    public void Every_mutation_is_directly_preceded_by_the_latch_verify(string file, string mutation)
    {
        var lines = Lines(file);
        var mutations = Enumerable.Range(0, lines.Length).Where(i => lines[i].Contains(mutation)).ToList();

        Assert.Single(mutations);
        Assert.Matches(@"^\s*latch\.Verify\(\);\s*$", lines[mutations[0] - 1]);
    }

    [Fact]
    public void No_other_plugin_file_sends_an_event_or_writes_without_a_latch()
    {
        var latched = Writers.Select(w => ((object[])w)[0]!.ToString()!.Replace('/', Path.DirectorySeparatorChar)).ToHashSet();
        var mutation = new Regex(@"\.SendEvent\(|\brequest\.Write\(");

        foreach (var path in Directory.EnumerateFiles(PluginRoot, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(PluginRoot, path);

            if (latched.Contains(relative) || relative.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || relative.StartsWith("obj"))
            {
                continue;
            }

            // SaveSession's load is a different action (confirm-gated, and it replaces the running game on purpose).
            if (relative == Path.Combine("Session", "SaveSession.cs"))
            {
                continue;
            }

            Assert.DoesNotMatch(mutation, File.ReadAllText(path));
        }
    }

    [Fact]
    public void The_latch_decides_through_the_shared_pure_rule()
    {
        var source = string.Join('\n', Lines("Writes/WriteGuard.cs"));

        Assert.Contains("WriteRules.LatchRefusal(", source);
        Assert.Matches(@"if \(reason is not null\)\s*\{\s*throw new ArgumentException\(reason\);", source);
    }

    [Fact]
    public void Every_writing_route_acquires_the_guard_and_hands_the_latch_to_its_writer()
    {
        var bridge = string.Join('\n', Lines("BridgeServer.cs"));

        foreach (var writer in new[] { "PropertyWriter.SetAsync", "EventSender.SendAsync", "NativeEventSender.SendAsync", "MessageCard.ReplyAsync", "LineupMover.MoveAsync", "LineupPicker.PickAsync" })
        {
            Assert.Matches(@"await using var latch = await (WriteGuard\.AcquireAsync|AcquireIfSendingAsync)\([^;]*;\s*(return await |var [^;]*;\s*return await )" + Regex.Escape(writer) + @"\([^;]*\blatch\);", bridge);
        }

        // /continue acquires its own latch (with the ContinueRule) and verifies it right before the press.
        var continueButton = string.Join('\n', Lines("Session/ContinueButton.cs"));
        Assert.Matches(@"await using var latch = dryRun \? WriteLatch\.None : await WriteGuard\.AcquireAsync\([^;]*new ContinueRule\(", continueButton);
    }
}
