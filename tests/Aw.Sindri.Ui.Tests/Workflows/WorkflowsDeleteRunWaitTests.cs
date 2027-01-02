using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>The Delete confirm while it waits for a cancelled run to end, third round (#4682): where the cancel's answer lands, which reads see the run end, and the way out.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsDeleteRunWaitTests
{
    private const string Waiting = "Cancel sent. Waiting for the run to end.";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // morning-check served off and opened; its delete is refused with the 115 golden, which names the run morning-check@1:1: the run form
    private async Task<WorkflowsPageViewModel> RunForm()
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        _f.ServeList(list);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        page.RequestDelete();
        await page.ConfirmDelete(Token);
        Assert.True(page.IsDeleteInFlightForm);
        return page;
    }

    // the runs list as served from now on, with the 115's run (the last row of the golden) in the given status
    private void ServeRunAs(string status)
    {
        var runs = Golden("workflows-slug-runs", "list-three");
        runs["runs"]![2]!["status"] = status;
        _f.Server.WorkflowRunsAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, runs.ToJsonString());
    }

    // every property the page says changed from now on, in order
    private static List<string> Told(WorkflowsPageViewModel page)
    {
        var told = new List<string>();
        page.PropertyChanged += (_, e) => told.Add(e.PropertyName ?? string.Empty);
        return told;
    }

    [Fact]
    public async Task A_cancel_answer_that_lands_on_the_reopened_Delete_form_turns_Delete_off_and_says_waiting()
    {
        var page = await RunForm();
        ServeRunAs("waiting");
        _f.Server.CancelWorkflowRunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelling = page.CancelDeleteRun(Token);
        page.Back();   // the run form can't be closed while its cancel is on the way; leaving the workflow closes it
        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();
        Assert.Equal((true, true), (page.IsDeleteOffForm, page.CanConfirmDelete));
        var told = Told(page);

        _f.Server.CancelWorkflowRunGate.SetResult();
        await cancelling;

        // the cancel went out, so Delete is held; the form has to say so, or Delete looks on and does nothing (#4682)
        Assert.Equal((true, false, Waiting), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
        Assert.Contains(nameof(WorkflowsPageViewModel.CanConfirmDelete), told, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_cancel_answer_that_lands_on_the_reopened_Delete_form_reads_the_runs_so_a_run_that_already_stopped_turns_Delete_on()
    {
        var page = await RunForm();
        _f.Server.CancelWorkflowRunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelling = page.CancelDeleteRun(Token);
        page.Back();
        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();
        var reads = _f.Server.WorkflowRunsCalls;
        ServeRunAs("cancelled");   // the run stopped by the time the cancel answers

        _f.Server.CancelWorkflowRunGate.SetResult();
        await cancelling;

        Assert.Equal(reads + 1, _f.Server.WorkflowRunsCalls);   // as on the form the cancel was pressed in: the run may have stopped already (#4682)
        Assert.Equal((true, true, "The run was cancelled."), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
    }

    // the cancel was accepted and the run has not ended: the Delete form waits
    private async Task<WorkflowsPageViewModel> WaitingForm()
    {
        var page = await RunForm();
        ServeRunAs("waiting");
        await page.CancelDeleteRun(Token);
        Assert.Equal((true, false, Waiting), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
        return page;
    }

    [Fact]
    public async Task The_runs_read_after_Run_now_sees_the_awaited_run_end()
    {
        var page = await WaitingForm();
        ServeRunAs("cancelled");
        _f.Server.StartWorkflowRunAnswer = RouteAnswer.UiScenarios("workflows-slug-runs", "queued");   // a queued run stays on the runs level, so the form stays open

        await page.RunNow(Token);

        Assert.Equal([Slug], _f.Server.StartedWorkflows);
        Assert.Equal((true, true, "The run was cancelled."), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));   // every runs read looks for the run's end (#4682)
    }

    [Fact]
    public async Task The_runs_read_after_the_editors_Reload_sees_the_awaited_run_end()
    {
        var page = await WaitingForm();
        ServeRunAs("cancelled");

        await page.ReloadEditor(Token);

        Assert.Equal((true, true, "The run was cancelled."), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
    }

    [Fact]
    public async Task A_second_press_of_Cancel_the_run_sends_no_second_cancel()
    {
        var page = await RunForm();
        ServeRunAs("waiting");
        _f.Server.CancelWorkflowRunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = page.CancelDeleteRun(Token);

        await page.CancelDeleteRun(Token);   // the double press: the first call is still on the way

        Assert.Equal((false, "Cancelling…"), (page.CanCancelDeleteRun, page.DeleteCancelRunText));
        Assert.Equal([RunId], _f.Server.CancelledWorkflowRuns);
        _f.Server.CancelWorkflowRunGate.SetResult();
        await first;
        await page.CancelDeleteRun(Token);   // and a press after the answer: the run form is gone, the Delete form waits

        Assert.Equal([RunId], _f.Server.CancelledWorkflowRuns);
        Assert.Equal((true, Waiting), (page.IsDeleteOffForm, page.DeleteRunNewsText));
    }

    [Fact]
    public async Task A_status_filter_on_the_runs_table_does_not_hide_the_awaited_run_from_the_watch()
    {
        var page = await WaitingForm();
        page.Runs.SetStatusFilter("failed");   // the table shows failed runs only: the waiting run is read, and filtered out

        await page.Show(Url, Token);

        Assert.Equal((false, Waiting), (page.CanConfirmDelete, page.DeleteRunNewsText));   // the run still goes: a filter must not turn Delete on (#4682)
        ServeRunAs("cancelled");
        await page.Show(Url, Token);

        Assert.Equal((true, "The run was cancelled."), (page.CanConfirmDelete, page.DeleteRunNewsText));   // and its end is seen behind the filter, not "isn't in the runs loaded here"
    }

    [Fact]
    public async Task A_run_that_is_not_among_the_runs_loaded_turns_Delete_on_and_says_to_check_it()
    {
        var page = await WaitingForm();
        var runs = Golden("workflows-slug-runs", "list-three");
        runs["runs"]!.AsArray().RemoveAt(index: 2);   // the awaited run is no longer served: newer runs pushed it to an older page
        _f.Server.WorkflowRunsAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, runs.ToJsonString());

        await page.Show(Url, Token);

        // the page can't see that run end, so it does not hold Delete for good: it says to check the run
        Assert.Equal((true, true, "Cancel sent. The run isn't in the runs loaded here, so check it before you delete."), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
    }

    [Fact]
    public async Task The_waiting_Delete_form_offers_Open_the_run_which_opens_the_cancelled_run()
    {
        var page = await WaitingForm();

        // a cancelled run that never ends holds Delete: the form gives the way to it, as the run form did (#4682). Cancel the run is not offered twice.
        Assert.Equal((true, true, false), (page.ShowsDeleteOpenRun, page.CanOpenDeleteRun, page.CanCancelDeleteRun));
        await page.OpenDeleteRun(Token);

        Assert.Equal((true, RunId, false), (page.IsRun, page.Run.Id, page.IsConfirmingDelete));
    }

    [Fact]
    public async Task Open_the_run_leaves_the_Delete_form_when_the_run_has_ended()
    {
        var page = await WaitingForm();
        var told = Told(page);
        ServeRunAs("cancelled");

        await page.Show(Url, Token);

        Assert.Equal((true, true, false, false), (page.IsDeleteOffForm, page.CanConfirmDelete, page.ShowsDeleteOpenRun, page.CanOpenDeleteRun));
        Assert.Contains(nameof(WorkflowsPageViewModel.ShowsDeleteOpenRun), told, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_Delete_form_that_waits_for_no_run_has_no_Open_the_run()
    {
        var page = await RunForm();
        Assert.Equal((true, true), (page.ShowsDeleteOpenRun, page.CanOpenDeleteRun));   // the run form's own
        _f.Server.CancelWorkflowRunAnswer = RouteAnswer.Problem("workflow-runs-run-cancel", "already-ended");

        await page.CancelDeleteRun(Token);

        Assert.Equal((true, true, false, false), (page.IsDeleteOffForm, page.CanConfirmDelete, page.ShowsDeleteOpenRun, page.CanOpenDeleteRun));
    }
}
