using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FootballManager.Api.Extensions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace FootballManager.Tests;

public class CareerNotesEndpointTests : IDisposable
{
    private readonly NotesFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private HttpClient Client(string? path, out ApiFactory factory)
    {
        var configured = new NotesApiFactory(path);
        factory = configured;
        var client = configured.CreateClient();
        client.DefaultRequestHeaders.Add(RequireMcpClientForWrites.HeaderName, RequireMcpClientForWrites.HeaderValue);
        return client;
    }

    private sealed class NotesApiFactory(string? path) : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            if (path is not null)
            {
                builder.UseSetting("CareerNotes:Path", path);
            }
        }
    }

    [Fact]
    public async Task Write_list_and_read_work_without_the_game()
    {
        var client = Client(_folder.Root, out var created);
        using var _ = created;

        var write = await client.PostAsJsonAsync("/api/v1/career-notes", new { save = "Ituano", season = "2028", topic = "plantel", mode = "append", content = "oi\n" });
        var list = await client.GetStringAsync("/api/v1/career-notes");
        var read = await client.GetStringAsync("/api/v1/career-notes/content?save=Ituano&season=2028&topic=plantel");

        Assert.Equal(HttpStatusCode.OK, write.StatusCode);
        Assert.Contains("\"plantel\"", list);
        Assert.Equal("oi\n", JsonDocument.Parse(read).RootElement.GetProperty("content").GetString());
    }

    [Fact]
    public async Task A_traversal_is_a_400_and_a_missing_note_a_404()
    {
        var client = Client(_folder.Root, out var created);
        using var _ = created;

        var bad = await client.GetAsync("/api/v1/career-notes/content?save=Ituano&season=2028&topic=..%2F..%2Fx");
        var missing = await client.GetAsync("/api/v1/career-notes/content?save=Ituano&season=2028&topic=plantel");

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Without_a_folder_the_answer_is_a_503_saying_how_to_configure_it()
    {
        Environment.SetEnvironmentVariable("MCPFM_NOTES_PATH", null);
        var client = Client(null, out var created);
        using var _ = created;

        var response = await client.GetAsync("/api/v1/career-notes");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("MCPFM_NOTES_PATH", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_write_without_the_MCP_header_is_refused_like_every_write()
    {
        var client = Client(_folder.Root, out var created);
        using var _ = created;
        client.DefaultRequestHeaders.Remove(RequireMcpClientForWrites.HeaderName);

        var response = await client.PostAsJsonAsync("/api/v1/career-notes", new { save = "Ituano", content = "x" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    [InlineData("garbage", true)]
    public void The_write_flag_defaults_to_on_and_reads_the_environment_variable(string? value, bool expected)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["MCPFM_NOTES_WRITE"] = value }).Build();

        Assert.Equal(expected, CareerNotesConfiguration.Read(configuration).Write);
    }

    [Fact]
    public void The_settings_come_from_the_environment_names_or_appsettings()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MCPFM_NOTES_PATH"] = "C:\\Notes",
            ["CareerNotes:Git"] = "true",
            ["MCPFM_NOTES_GIT_PUSH"] = "true"
        }).Build();

        var options = CareerNotesConfiguration.Read(configuration);

        Assert.Equal("C:\\Notes", options.Path);
        Assert.True(options.Git);
        Assert.True(options.GitPush);
        Assert.True(options.Write);
    }
}
