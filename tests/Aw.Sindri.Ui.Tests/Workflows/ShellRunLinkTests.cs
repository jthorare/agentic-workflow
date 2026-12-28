using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A link to a workflow run (#5368): a note's or a failed run's Needs-you row opens its page on Workflows, which marks an ended run seen; a question's row does too, where the question shows in full with its choices (#6179).</summary>
[Lane(TestLane.Unit)]
public sealed class ShellRunLinkTests
{
    private const string SecondRun = "morning-check@1:2";

    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    public ShellRunLinkTests()
    {
        _server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        _server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        _server.WorkflowRunAnswers[RunId] = RouteAnswer.Api("workflow-runs-run", "finished");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DeepLink Link(string run) => DeepLink.TryParse("workflow-run/" + run, out var link) ? link : throw new InvalidOperationException(run);

    private async Task<ShellViewModel> Restored()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        return shell;
    }

    private async Task<ShellViewModel> Shell()
    {
        var shell = await Restored();
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);
        return shell;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    private static Task Landed(ShellViewModel shell, string run) =>
        Until(() => shell.Workflows.IsRun && string.Equals(shell.Workflows.Run.Id, run, StringComparison.Ordinal) && !shell.Workflows.Run.IsReading);

    // One served row about the run, in the shape Sindri gives each kind: no item, and the run's route as its open target.
    private void ServeRow(string id, string kind)
    {
        var list = GoldenFiles.Node("needs-you", "fixture");
        var rows = list["rows"]!.AsArray();
        var row = rows.Single(static r => string.Equals((string?)r!["id"], "failure:service:heartbeat", StringComparison.Ordinal))!;
        rows.Clear();
        row["id"] = id;
        row["kind"] = kind;
        row["subject"]!["kind"] = "workflow-run";
        row["subject"]!["id"] = "morning-check.1:1";
        row["primaryAction"] = null;
        row["actions"] = new System.Text.Json.Nodes.JsonArray();
        row["open"]!["route"] = "workflow-run/" + RunId;
        row["open"]!["label"] = "Open the run";
        rows.Add(row);
        _server.NeedsYouView = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
    }

    [Theory]
    [InlineData("workflow-notify:morning-check@1:1:notify", "workflow-notify")]
    [InlineData("run-failed:morning-check@1:1", "run-failed")]
    public Task Opening_a_note_or_a_failed_run_row_lands_on_that_run(string id, string kind) => UiThread.Run(async () =>
    {
        ServeRow(id, kind);
        var shell = await Shell();
        // a note is listed under Notices, a failed run among the rows that need you
        if (string.Equals(kind, "workflow-notify", StringComparison.Ordinal))
        {
            await Until(() => shell.Notices.Rows.Count == 1);
            shell.OpenNotice(shell.Notices.Rows[0]);
        }
        else
        {
            await Until(() => shell.NeedsYou.Row(id) is not null);
            shell.OpenNeedsYouRow(id);
        }

        await Landed(shell, RunId);

        Assert.Equal((PageId.Workflows, false), (shell.CurrentPage, shell.IsSheetOpen));
        Assert.Equal((Slug, false), (shell.Workflows.Runs.Slug, shell.Workflows.Run.IsFailed));
        Assert.Equal(shell.Workflows.Rows.Single(static r => string.Equals(r.Slug, Slug, StringComparison.Ordinal)).NameText, shell.Workflows.CrumbText);   // the crumb goes back to the workflow's runs
    }, Token);

    [Fact]
    public Task Opening_a_question_row_lands_on_the_run_that_asks() => UiThread.Run(async () =>
    {
        const string id = "question:morning-check@1:1:ask";
        ServeRow(id, "question");
        var shell = await Shell();
        await Until(() => shell.NeedsYou.Row(id) is not null);

        shell.OpenNeedsYouRow(id);
        await Landed(shell, RunId);

        Assert.Equal((PageId.Workflows, false), (shell.CurrentPage, shell.IsSheetOpen));
    }, Token);

    [Fact]
    public Task The_inbox_card_of_a_question_opens_the_run_that_asks() => UiThread.Run(async () =>
    {
        const string id = "question:morning-check@1:1:ask";
        ServeRow(id, "question");
        var shell = await Shell();
        await Until(() => shell.NeedsYou.Row(id) is not null);
        shell.OpenNeedsYouInbox();
        shell.Inbox.Select(id);
        Assert.True(shell.Inbox.Card?.AnswersOnRun);

        shell.Inbox.OpenRun();
        await Landed(shell, RunId);

        Assert.Equal(PageId.Workflows, shell.CurrentPage);
    }, Token);

    [Fact]
    public Task An_ended_run_opened_by_its_link_is_marked_seen_once() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.Navigate(Link(RunId));
        await Landed(shell, RunId);
        await Until(() => _server.SeenWorkflowRuns.Count > 0);
        await shell.Workflows.RetryRun(Token);   // a second read of the open run is not a second open

        Assert.Equal([RunId], _server.SeenWorkflowRuns, StringComparer.Ordinal);
    }, Token);

    [Theory]
    [InlineData("morning-check@1:9")]
    [InlineData("deleted-flow@1:1")]
    public Task A_run_that_no_longer_exists_shows_the_pages_failed_text(string run) => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.Navigate(Link(run));
        await Landed(shell, run);

        Assert.True(shell.Workflows.Run.IsFailed);
        Assert.StartsWith("Couldn't read the run just now.", shell.Workflows.Run.FailedText, StringComparison.Ordinal);
        Assert.Empty(_server.SeenWorkflowRuns);
    }, Token);

    [Fact]
    public Task A_link_followed_on_the_Workflows_page_replaces_the_run_shown() => UiThread.Run(async () =>
    {
        var second = Golden("workflow-runs-run", "finished");
        second["id"] = SecondRun;
        _server.WorkflowRunAnswers[SecondRun] = new RouteAnswer(HttpStatusCode.OK, second.ToJsonString());
        var shell = await Shell();
        shell.Navigate(Link(RunId));
        await Landed(shell, RunId);

        shell.Navigate(Link(SecondRun));
        await Landed(shell, SecondRun);

        Assert.False(shell.Workflows.Run.IsFailed);
    }, Token);

    [Fact]
    public Task A_link_followed_on_another_workflows_run_that_did_not_start_opens_the_linked_run() => UiThread.Run(async () =>
    {
        const string other = "other-flow@1:5";
        var shell = await Shell();
        shell.GoTo(PageId.Workflows);
        await Until(() => !shell.Workflows.IsReading);
        await shell.Workflows.OpenWorkflow("other-flow", Token);
        shell.Workflows.Run.ExpectStarting(other);
        await shell.Workflows.OpenRun(other, Token);
        shell.Workflows.Run.MarkDidNotStart(other);
        Assert.True(shell.Workflows.Run.DidNotStart);

        shell.Navigate(Link(RunId));

        await Landed(shell, RunId);
    }, Token);

    [Fact]
    public Task A_link_followed_before_Sindri_answers_opens_the_run_once_it_does() => UiThread.Run(async () =>
    {
        var shell = await Restored();
        shell.Navigate(Link(RunId));
        Assert.Equal(0, _server.WorkflowRunCalls);

        _ = shell.Run(Token);

        await Landed(shell, RunId);
    }, Token);

    [Fact]
    public Task Leaving_the_page_during_the_read_leaves_the_run_closed() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        _server.WorkflowsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Navigate(Link(RunId));
        await Until(() => shell.Workflows.IsListReadOnTheWay);

        shell.GoTo(PageId.Home);
        _server.WorkflowsGate.SetResult();
        await Until(() => !shell.Workflows.IsListReadOnTheWay);

        Assert.Equal((true, 0), (shell.Workflows.IsList, _server.WorkflowRunCalls));
        Assert.Empty(_server.SeenWorkflowRuns);
    }, Token);
}
