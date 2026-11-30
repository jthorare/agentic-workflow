using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// Show older runs (#3305): Sindri serves a workflow's newest 50 runs and says when older ones exist; the runs list then offers the next page, appends it under
/// the rows shown (the shown rows stay the same objects, so the list keeps its scroll), says so while it loads and when it fails, and keeps the older rows on a re-read.
/// </summary>
[Lane(TestLane.Unit)]
public sealed partial class RunsShowOlderTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A page of runs, newest first: each occurrence ended (or, for "running", started) that many minutes before the fixture's clock.
    private static RouteAnswer Runs(bool more, params (int Occurrence, string Status)[] runs)
    {
        var rows = new JsonArray();
        foreach (var (occurrence, status) in runs)
        {
            rows.Add(new JsonObject
            {
                ["id"] = string.Create(CultureInfo.InvariantCulture, $"{Slug}@1:{occurrence}"),
                ["revision"] = 1,
                ["status"] = status,
                ["trigger"] = "schedule",
                ["startedAt"] = Now.AddMinutes(-occurrence).ToString("O", CultureInfo.InvariantCulture),
                ["endedAt"] = null,
                ["error"] = null,
            });
        }

        return new RouteAnswer(HttpStatusCode.OK, new JsonObject { ["slug"] = Slug, ["runs"] = rows, ["more"] = more }.ToJsonString());
    }

    private static string At(int occurrence) => string.Create(CultureInfo.InvariantCulture, $"{Slug}@1:{occurrence}");

    private static string[] Ids(RunsViewModel runs) => [.. runs.Rows.Select(static r => r.Id[(r.Id.IndexOf(':', StringComparison.Ordinal) + 1)..])];

    private async Task<RunsViewModel> Opened()
    {
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        return page.Runs;
    }

    private void ServeNewest(bool more, params (int Occurrence, string Status)[] runs) => _f.Server.WorkflowRunsAnswers[Slug] = Runs(more, runs);

    [Fact]
    public async Task Back_from_a_run_page_re_reads_the_runs_and_keeps_the_pages_shown_so_far()
    {
        ServeNewest(more: true, (5, "running"), (4, "succeeded"), (3, "failed"));
        _f.Server.WorkflowRunsPageAnswer = (_, before) => string.Equals(before, At(3), StringComparison.Ordinal) ? Runs(more: false, (2, "succeeded"), (1, "succeeded")) : null;
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.Runs.ShowMore(Url, Token);
        var run = Slug + "@1:5";
        _f.Server.WorkflowRunAnswers[run] = RouteAnswer.Api("workflow-runs-run", "running");
        await page.OpenRun(run, Token);
        ServeNewest(more: true, (6, "running"), (5, "succeeded"), (4, "succeeded"));   // a run came in while the run page was open

        page.Back();   // #4504: Back reads the runs again

        Assert.Equal(["6", "5", "4", "3", "2", "1"], Ids(page.Runs));   // the newest page moved, and the older pages stay under it
        Assert.False(page.Runs.HasMore);
    }

    [Fact]
    public async Task Show_older_runs_works_on_the_next_workflow_while_the_old_workflows_read_is_still_on_the_way()
    {
        ServeNewest(more: true, (5, "running"), (4, "succeeded"), (3, "failed"));
        _f.Server.WorkflowRunsAnswers["weekly-report"] = Runs(more: true, (99, "succeeded"), (98, "succeeded"));
        _f.Server.WorkflowRunsPageAnswer = (slug, _) => string.Equals(slug, "weekly-report", StringComparison.Ordinal) ? Runs(more: false, (97, "succeeded")) : Runs(more: false, (2, "succeeded"));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.WorkflowRunsPageGate = gate;
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        var stale = page.Runs.ShowMore(Url, Token);

        await page.OpenWorkflow("weekly-report", Token);

        Assert.True(page.Runs.CanShowMore);   // the old workflow's read does not hold this one's button
        gate.SetResult();
        await stale;
        Assert.Equal(["99", "98"], Ids(page.Runs));   // and its page never lands here
        await page.Runs.ShowMore(Url, Token);
        Assert.Equal(["99", "98", "97"], Ids(page.Runs));
    }

    [Fact]
    public async Task A_Show_older_page_read_before_a_same_workflow_re_read_is_still_appended()
    {
        ServeNewest(more: true, (5, "running"), (4, "succeeded"), (3, "failed"));
        _f.Server.WorkflowRunsPageAnswer = (_, _) => Runs(more: false, (2, "succeeded"), (1, "succeeded"));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.WorkflowRunsPageGate = gate;
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        var older = page.Runs.ShowMore(Url, Token);
        ServeNewest(more: true, (6, "running"), (5, "succeeded"), (4, "succeeded"));   // a run came in: 3 slid off the newest page

        await page.RetryRuns(Token);   // an event re-reads the open workflow while Show older is on the way (#4558)
        gate.SetResult();
        await older;

        Assert.Equal(["6", "5", "4", "3", "2", "1"], Ids(page.Runs));   // the page lands, and 3 (pushed off the newest page) is not lost between them
        Assert.False(page.Runs.HasMore);
    }

    [Fact]
    public async Task A_stale_Show_older_page_is_dropped_when_the_workflow_is_left_and_opened_again()
    {
        ServeNewest(more: true, (5, "running"), (4, "succeeded"), (3, "failed"));
        _f.Server.WorkflowRunsAnswers["weekly-report"] = Runs(more: false, (99, "succeeded"));
        _f.Server.WorkflowRunsPageAnswer = (_, _) => Runs(more: false, (2, "succeeded"), (1, "succeeded"));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.WorkflowRunsPageGate = gate;
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        var stale = page.Runs.ShowMore(Url, Token);

        await page.OpenWorkflow("weekly-report", Token);
        await page.OpenWorkflow(Slug, Token);   // A -> B -> A: the page asked for the first A is not the second A's
        gate.SetResult();
        await stale;

        Assert.Equal(["5", "4", "3"], Ids(page.Runs));
        Assert.True(page.Runs.CanShowMore);
    }

    [Fact]
    public async Task Show_older_pressed_during_a_re_read_misses_no_older_run_when_a_newer_one_was_removed()
    {
        ServeNewest(more: true, (5, "succeeded"), (4, "succeeded"), (3, "succeeded"));
        var server = new[] { 4, 3, 2, 1 };   // run 5 was removed since the page was read
        _f.Server.WorkflowRunsPageAnswer = (_, before) => Runs(more: false, [.. server.Where(n => n < int.Parse(before[(before.LastIndexOf(':') + 1)..], CultureInfo.InvariantCulture)).Select(static n => (n, "succeeded"))]);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        var reread = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.WorkflowGates[Slug] = reread;
        var reading = page.RetryRuns(Token);   // the re-read is on the way

        await page.Runs.ShowMore(Url, Token);

        Assert.Equal(["5", "4", "3", "2", "1"], Ids(page.Runs));   // the page starts after run 3, the oldest shown, so 2 is on it whatever moved above
        reread.SetResult();
        await reading;
    }

    [Fact]
    public async Task Older_runs_on_the_server_offer_Show_older_runs()
    {
        ServeNewest(more: true, (5, "running"), (4, "succeeded"), (3, "failed"));

        var runs = await Opened();

        Assert.Equal((true, true, "Show older runs"), (runs.HasMore, runs.CanShowMore, runs.ShowMoreText));
    }

    [Fact]
    public async Task No_older_runs_offer_nothing()
    {
        var runs = await Opened();   // the list-three golden: more is false

        Assert.Equal((false, false), (runs.HasMore, runs.CanShowMore));
    }

    [Fact]
    public async Task Show_older_runs_reads_past_the_shown_runs_and_appends_them_under_the_same_rows()
    {
        ServeNewest(more: true, (5, "running"), (4, "succeeded"), (3, "failed"));
        _f.Server.WorkflowRunsPageAnswer = (_, before) => string.Equals(before, At(3), StringComparison.Ordinal) ? Runs(more: false, (2, "succeeded"), (1, "succeeded")) : null;
        var runs = await Opened();
        var first = runs.Rows[0];

        await runs.ShowMore(Url, Token);

        Assert.Equal([(Slug, At(3))], _f.Server.WorkflowRunsPages);
        Assert.Equal(["5", "4", "3", "2", "1"], Ids(runs), StringComparer.Ordinal);
        Assert.Same(first, runs.Rows[0]);   // appended, not rebuilt: the list keeps its scroll
        Assert.Equal((false, false), (runs.HasMore, runs.CanShowMore));
        Assert.Equal("1 running · 5 runs", runs.Head);
    }

    [Fact]
    public async Task Each_press_reads_the_page_after_every_run_shown_so_far()
    {
        ServeNewest(more: true, (6, "succeeded"), (5, "succeeded"));
        _f.Server.WorkflowRunsPageAnswer = (_, before) => before switch
        {
            _ when string.Equals(before, At(5), StringComparison.Ordinal) => Runs(more: true, (4, "succeeded"), (3, "succeeded")),
            _ when string.Equals(before, At(3), StringComparison.Ordinal) => Runs(more: false, (2, "succeeded")),
            _ => null,
        };
        var runs = await Opened();

        await runs.ShowMore(Url, Token);
        await runs.ShowMore(Url, Token);

        Assert.Equal([(Slug, At(5)), (Slug, At(3))], _f.Server.WorkflowRunsPages);
        Assert.Equal(["6", "5", "4", "3", "2"], Ids(runs), StringComparer.Ordinal);
        Assert.False(runs.HasMore);
    }

    [Fact]
    public async Task A_run_already_shown_is_not_listed_twice_when_new_runs_pushed_the_page_down()
    {
        ServeNewest(more: true, (5, "succeeded"), (4, "succeeded"));
        _f.Server.WorkflowRunsPageAnswer = (_, _) => Runs(more: false, (4, "succeeded"), (3, "succeeded"));   // a new run since: the page starts one run later
        var runs = await Opened();

        await runs.ShowMore(Url, Token);

        Assert.Equal(["5", "4", "3"], Ids(runs), StringComparer.Ordinal);
    }

    [Fact]
    public async Task While_older_runs_load_the_button_says_so_and_a_second_press_does_nothing()
    {
        ServeNewest(more: true, (5, "succeeded"), (4, "succeeded"));
        _f.Server.WorkflowRunsPageAnswer = (_, _) => Runs(more: false, (3, "succeeded"));
        var runs = await Opened();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.WorkflowRunsPageGate = gate;

        var loading = runs.ShowMore(Url, Token);
        Assert.Equal((true, false, "Loading older runs…"), (runs.IsLoadingMore, runs.CanShowMore, runs.ShowMoreText));
        await runs.ShowMore(Url, Token);   // ignored: one read at a time
        gate.SetResult();
        await loading;

        _ = Assert.Single(_f.Server.WorkflowRunsPages);
        Assert.Equal(["5", "4", "3"], Ids(runs), StringComparer.Ordinal);
        Assert.False(runs.IsLoadingMore);
    }

    [Fact]
    public async Task A_failed_read_says_so_keeps_the_rows_and_Try_again_reads_the_same_page()
    {
        ServeNewest(more: true, (5, "succeeded"), (4, "succeeded"));
        var calls = 0;
        _f.Server.WorkflowRunsPageAnswer = (_, _) => ++calls == 1 ? RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-UI-002", "Sindri is not answering") : Runs(more: false, (3, "succeeded"));
        var runs = await Opened();

        await runs.ShowMore(Url, Token);

        Assert.True(runs.IsMoreFailed);
        Assert.StartsWith("Couldn't load older runs just now. ", runs.MoreFailedText, StringComparison.Ordinal);
        Assert.Equal((true, true, "Try again"), (runs.HasMore, runs.CanShowMore, runs.ShowMoreText));
        Assert.Equal(["5", "4"], Ids(runs), StringComparer.Ordinal);

        await runs.ShowMore(Url, Token);

        Assert.Equal([(Slug, At(4)), (Slug, At(4))], _f.Server.WorkflowRunsPages);
        Assert.Equal((false, string.Empty), (runs.IsMoreFailed, runs.MoreFailedText));
        Assert.Equal(["5", "4", "3"], Ids(runs), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_re_read_keeps_the_older_runs_and_every_run_the_new_page_pushed_out()
    {
        ServeNewest(more: true, (5, "succeeded"), (4, "succeeded"), (3, "succeeded"));
        _f.Server.WorkflowRunsPageAnswer = (_, _) => Runs(more: false, (2, "succeeded"), (1, "succeeded"));
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.Runs.ShowMore(Url, Token);
        ServeNewest(more: true, (6, "running"), (5, "succeeded"), (4, "succeeded"));   // a new run: 3 slid off the newest page

        await page.RetryRuns(Token);

        Assert.Equal(["6", "5", "4", "3", "2", "1"], Ids(page.Runs), StringComparer.Ordinal);
        Assert.False(page.Runs.HasMore);   // the last older page said none are left
        Assert.Equal("1 running · 6 runs", page.Runs.Head);
    }

    [Fact]
    public async Task The_page_button_reads_the_open_workflows_next_page()
    {
        ServeNewest(more: true, (5, "succeeded"));
        _f.Server.WorkflowRunsPageAnswer = (_, _) => Runs(more: false, (4, "succeeded"));
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);

        await page.ShowOlderRuns(Token);

        Assert.Equal(["5", "4"], Ids(page.Runs), StringComparer.Ordinal);
    }
}
