using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Sheet;

[Lane(TestLane.Unit)]
public sealed class SessionStatusContextTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    [Fact]
    public async Task Folder_error_survives_refresh_but_clears_when_the_same_sheet_reopens()
    {
        const string reference = "codex/bbbbbbbb-0000-4000-8000-000000000002";
        var sheet = new SessionSheetViewModel(new FakeSindriApi());
        await sheet.Open(_api, reference, TestContext.Current.CancellationToken);
        Assert.Equal("/work/web", sheet.WorkingDirectory);
        sheet.DirectoryOpened(sheet.WorkingDirectory, opened: false);
        await sheet.Refresh(_api, TestContext.Current.CancellationToken);
        Assert.NotEmpty(sheet.DirectoryProblem);

        await sheet.Open(_api, reference, TestContext.Current.CancellationToken);

        Assert.Empty(sheet.DirectoryProblem);
        Assert.Equal("/work/web", sheet.WorkingDirectory);
    }

    [Theory]
    [InlineData("running", "record", "Reported by Claude Code")]
    [InlineData("asking", "hook", "From the session’s hook")]
    [InlineData("idle", "transcript", "Estimated from the last transcript update")]
    [InlineData("unknown", "none", null)]
    public async Task Status_shows_duration_without_a_command_catalog_and_explains_known_sources(string state, string source, string? detection)
    {
        var answer = RouteAnswer.Api("sessions-id", "codex-hook");
        var body = JsonNode.Parse(answer.Body)!; // why: the golden is a JSON object
        var session = body["session"]!; // why: the golden contains one session
        session["state"] = state;
        session["stateSource"] = source;
        session["estimated"] = source == "transcript";
        if (state != "asking")
        {
            session["asking"] = null;
        }

        var server = new FakeSindriApi { SessionOneBody = (_, _) => answer with { Body = body.ToJsonString() } };
        var sheet = new SessionSheetViewModel(server);
        await sheet.Open(_api, "codex/bbbbbbbb-0000-4000-8000-000000000002", TestContext.Current.CancellationToken);

        Assert.StartsWith("In this status for ", sheet.InStatusText, StringComparison.Ordinal);
        Assert.Equal(detection, sheet.Fields.SingleOrDefault(f => f.Label == "How this was detected")?.Value);
        Assert.Contains("Branch unavailable", sheet.RepoWorktreeSubtitle, StringComparison.Ordinal);
        Assert.DoesNotContain(sheet.Heading, sheet.RepoWorktreeSubtitle, StringComparison.Ordinal);
    }
}
