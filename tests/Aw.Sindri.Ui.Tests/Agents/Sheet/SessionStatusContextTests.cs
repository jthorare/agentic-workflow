using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Agents.Sheet;

[Lane(TestLane.Unit)]
public sealed class SessionStatusContextTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Missing_status_timestamp_has_no_duration_or_since_field_even_after_a_tick()
    {
        var answer = RouteAnswer.Api("sessions-id", "codex-hook");
        var body = JsonNode.Parse(answer.Body)!; // why: the golden is a JSON object
        var session = body["session"]!; // why: the golden contains one session
        session["since"] = DateTimeOffset.MinValue;
        session["state"] = "idle";
        session["asking"] = null;
        var server = new FakeSindriApi { SessionOneBody = (_, _) => answer with { Body = body.ToJsonString() } };
        var view = (await server.Session(_api, "codex", "bbbbbbbb-0000-4000-8000-000000000002", Token)).Value;
        var sheet = new SessionSheetViewModel(server);
        await sheet.Open(_api, view.Session.Ref, Token);
        var clock = new FakeTimeProvider(A.Noon);
        var row = new SessionRowViewModel(view.Session, focusRow: null, new FakeClipboard(), clock);

        Assert.Empty(sheet.InStatusText);
        Assert.DoesNotContain(sheet.Fields, field => field.Label == Labels.SheetSince);
        Assert.Equal(Labels.EmptyCell, row.SinceText);
        clock.Advance(TimeSpan.FromMinutes(1));
        row.Age();
        Assert.Equal(Labels.EmptyCell, row.SinceText);
        row.Update(view.Session with { Since = A.Noon });
        Assert.Equal(Labels.Age(TimeSpan.FromMinutes(1)), row.SinceText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Directory_copy_survives_refresh_until_session_or_path_changes(bool switchSession)
    {
        var answer = RouteAnswer.Api("sessions-id", "codex-hook");
        var body = JsonNode.Parse(answer.Body)!; // why: the golden is a JSON object
        var server = new FakeSindriApi { SessionOneBody = (_, _) => answer with { Body = body.ToJsonString() } };
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new FakeClipboard { WriteGate = gate };
        var clock = new FakeTimeProvider(A.Noon);
        var sheet = new SessionSheetViewModel(server);
        sheet.Wire(new CatalogViewModel(clipboard, clock), clock);
        await sheet.Open(_api, "codex/bbbbbbbb-0000-4000-8000-000000000002", Token);

        var pending = sheet.CopyDirectory(Token);
        await sheet.Refresh(_api, Token);
        gate.SetResult(true);
        await pending;
        Assert.Equal(Labels.Copied, sheet.DirectoryCopy?.Label);
        if (switchSession)
        {
            const string other = "codex/cccccccc-0000-4000-8000-000000000003";
            body["session"]!["ref"] = other; // why: the golden contains one session
            await sheet.Open(_api, other, Token);
        }
        else
        {
            body["cwd"] = "/work/other";
            await sheet.Refresh(_api, Token);
        }

        Assert.Equal("Copy working directory", sheet.DirectoryCopy?.Label);
    }

    [Fact]
    public async Task Folder_error_survives_refresh_but_clears_when_the_same_sheet_reopens()
    {
        const string reference = "codex/bbbbbbbb-0000-4000-8000-000000000002";
        var sheet = new SessionSheetViewModel(new FakeSindriApi());
        await sheet.Open(_api, reference, TestContext.Current.CancellationToken);
        Assert.Equal("/work/web", sheet.WorkingDirectory);
        await sheet.OpenDirectory();
        await sheet.Refresh(_api, TestContext.Current.CancellationToken);
        Assert.NotEmpty(sheet.DirectoryProblem);

        await sheet.Open(_api, reference, TestContext.Current.CancellationToken);

        Assert.Empty(sheet.DirectoryProblem);
        Assert.Equal("/work/web", sheet.WorkingDirectory);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_late_folder_failure_cannot_overwrite_a_reopen_or_a_newer_success(bool reopen)
    {
        const string reference = "codex/bbbbbbbb-0000-4000-8000-000000000002";
        var answer = RouteAnswer.Api("sessions-id", "codex-hook");
        var body = JsonNode.Parse(answer.Body)!; // why: the golden is a JSON object
        var path = Path.GetFullPath("/work/web");
        body["cwd"] = path;
        var server = new FakeSindriApi { SessionOneBody = (_, _) => answer with { Body = body.ToJsonString() } };
        var first = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var launcher = new FakeFolderLauncher();
        launcher.Replies.Enqueue(first.Task);
        launcher.Replies.Enqueue(Task.FromResult(false));
        launcher.Replies.Enqueue(Task.FromResult(true));
        var sheet = new SessionSheetViewModel(server, launcher);
        await sheet.Open(_api, reference, TestContext.Current.CancellationToken);

        var pending = sheet.OpenDirectory();
        Assert.Equal(path, launcher.LastPath);
        if (reopen)
        {
            await sheet.Open(_api, reference, TestContext.Current.CancellationToken);
        }
        else
        {
            await sheet.OpenDirectory();
            Assert.NotEmpty(sheet.DirectoryProblem);
            await sheet.OpenDirectory();
            Assert.Empty(sheet.DirectoryProblem);
        }

        first.SetResult(false);
        await pending;
        Assert.Empty(sheet.DirectoryProblem);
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
