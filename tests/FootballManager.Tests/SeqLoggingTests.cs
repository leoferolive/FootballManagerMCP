using System.Collections;
using System.Reflection;
using FootballManager.Api.Extensions;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace FootballManager.Tests;

public class SeqLoggingTests
{
    private static IConfiguration Config(string? serverUrl) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(serverUrl is null ? [] : [new("Seq:ServerUrl", serverUrl)])
            .Build();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Without_a_server_URL_Seq_isnt_configured(string? serverUrl)
    {
        Assert.Null(SeqLogging.GetServerUrl(Config(serverUrl)));
    }

    [Fact]
    public void A_configured_server_URL_is_returned_trimmed()
    {
        Assert.Equal("http://localhost:5342", SeqLogging.GetServerUrl(Config(" http://localhost:5342 ")));
    }

    [Fact]
    public void The_Seq_sink_is_added_only_when_configured()
    {
        // The test's own sink is always there; Seq's (wrapped by Serilog in a batching sink) comes on top of it.
        Assert.Single(SinkTypes(Config(null)));
        Assert.Equal(2, SinkTypes(Config("http://localhost:5342")).Count);
    }

    // Serilog exposes no list of a logger's sinks, so read the sinks out of its aggregate sink.
    private static List<object> SinkTypes(IConfiguration configuration)
    {
        using var logger = new LoggerConfiguration()
            .WriteTo.Sink(new NullSink())
            .WriteToSeqIfConfigured(configuration)
            .CreateLogger();

        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        var aggregate = logger.GetType().GetField("_sink", Private)?.GetValue(logger);
        var sinks = aggregate?.GetType().GetField("_sinks", Private)?.GetValue(aggregate) as IEnumerable;

        Assert.NotNull(sinks);
        return sinks.Cast<object>().ToList();
    }

    private sealed class NullSink : ILogEventSink
    {
        public void Emit(LogEvent logEvent) { }
    }
}
