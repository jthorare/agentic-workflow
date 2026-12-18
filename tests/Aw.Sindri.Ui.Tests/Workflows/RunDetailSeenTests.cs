using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>Opening an ended run marks it seen once, so a failed run leaves Home (#3753) and a run's notes leave Needs you (#5368); a read alone sends no write.</summary>
[Lane(TestLane.Unit)]
public sealed class RunDetailSeenTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Opening_a_failed_run_sends_the_seen_mark_once()
    {
        ServeFailed();

        _ = await _f.OpenedRun(Token);

        Assert.Equal([RunId], _f.Server.SeenWorkflowRuns, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Opening_a_succeeded_run_sends_the_seen_mark_once_so_its_notes_clear()
    {
        var run = await _f.OpenedRun(Token);

        Assert.Equal("✓ Succeeded", run.ChipGlyph + " " + run.ChipWord);
        Assert.Equal([RunId], _f.Server.SeenWorkflowRuns, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Opening_a_run_that_is_still_going_sends_no_seen_mark()
    {
        var served = Golden("workflow-runs-run", "finished");
        served["status"] = "running";
        served["endedAt"] = null;
        _f.ServeRun(served);

        _ = await _f.OpenedRun(Token);

        Assert.Empty(_f.Server.SeenWorkflowRuns);
    }

    [Fact]
    public async Task Reading_the_open_failed_run_again_sends_no_second_seen_mark()
    {
        ServeFailed();
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        var reads = _f.Server.WorkflowRunCalls;

        await page.Show(Url, Token);   // the page is shown again: it reads the open run again
        await page.RetryRun(Token);

        Assert.Equal(reads + 2, _f.Server.WorkflowRunCalls);
        Assert.Equal([RunId], _f.Server.SeenWorkflowRuns, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refused_seen_mark_still_shows_the_run()
    {
        ServeFailed();
        _f.Server.MarkWorkflowRunSeenAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-GRAPH-101", "the mark failed");

        var run = await _f.OpenedRun(Token);

        Assert.Equal([RunId], _f.Server.SeenWorkflowRuns, StringComparer.Ordinal);
        Assert.Equal(("✕ Failed", "node 'agent' failed", false, false), (run.ChipGlyph + " " + run.ChipWord, run.ErrorText, run.IsFailed, run.HasNotice));
    }

    [Fact]
    public async Task A_run_that_ends_while_the_window_is_away_is_marked_seen_when_the_window_comes_forward()
    {
        var page = await OnALiveRun();
        await page.Run.SetInFront(inFront: false);   // closed to the tray, minimised or behind another window

        ServeEnded();
        await page.Show(Url, Token);   // the event follower reads the open run again

        Assert.Equal("✓ Succeeded", page.Run.ChipGlyph + " " + page.Run.ChipWord);
        Assert.Empty(_f.Server.SeenWorkflowRuns);   // nobody saw the end, so its notes stay (#5368)

        await page.Run.SetInFront(inFront: true);
        await page.Run.SetInFront(inFront: false);
        await page.Run.SetInFront(inFront: true);

        Assert.Equal([RunId], _f.Server.SeenWorkflowRuns, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_run_that_ends_on_screen_is_marked_seen_at_once()
    {
        var page = await OnALiveRun();

        ServeEnded();
        await page.Show(Url, Token);

        Assert.Equal([RunId], _f.Server.SeenWorkflowRuns, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Leaving_the_run_page_drops_a_mark_that_waits_for_the_window()
    {
        var page = await OnALiveRun();
        await page.Run.SetInFront(inFront: false);
        ServeEnded();
        await page.Show(Url, Token);

        page.Back();
        await page.Run.SetInFront(inFront: true);

        Assert.Empty(_f.Server.SeenWorkflowRuns);
    }

    // The window in front, on the page of a run that is still going.
    private async Task<WorkflowsPageViewModel> OnALiveRun()
    {
        var served = Golden("workflow-runs-run", "finished");
        served["status"] = "running";
        served["endedAt"] = null;
        _f.ServeRun(served);
        var page = await _f.Shown(Token);
        await page.Run.SetInFront(inFront: true);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        return page;
    }

    private void ServeEnded() => _f.ServeRun(Golden("workflow-runs-run", "finished"));

    private void ServeFailed()
    {
        var served = Golden("workflow-runs-run", "finished");
        served["status"] = "failed";
        served["error"] = "node 'agent' failed";
        _f.ServeRun(served);
    }
}
