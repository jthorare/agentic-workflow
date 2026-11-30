using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>The Delete confirm's leftovers (#4593): a delete on the way is its own workflow's, Pause after a 114 on a stale row, the refusal that says the workflow is off now, and Cancel the run.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsDeleteLeftoversTests
{
    private const string Other = "weekly-report";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // morning-check as the list serves it: active (1) or off (null). weekly-report is off in the golden.
    private void ServeState(int? active)
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = active;
        _f.ServeList(list);
    }

    private async Task<WorkflowsPageViewModel> Opened(int? active)
    {
        ServeState(active);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        return page;
    }

    [Fact]
    public async Task A_delete_on_the_way_turns_off_only_its_own_workflows_Delete()
    {
        var page = await Opened(active: null);
        _f.Server.DeleteWorkflowGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.RequestDelete();
        var sent = page.ConfirmDelete(Token);

        await page.OpenWorkflow(Other, Token);
        page.RequestDelete();

        Assert.Equal((true, false, true, "Delete"), (page.IsDeleteOffForm, page.IsDeleting, page.CanConfirmDelete, page.DeleteYesText));   // the other workflow's Delete is on (#4593)

        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();

        Assert.Equal((true, true, false, "Deleting…"), (page.IsDeleteOffForm, page.IsDeleting, page.CanConfirmDelete, page.DeleteYesText));   // its own is still off
        _f.Server.DeleteWorkflowGate.SetResult();
        await sent;
        _ = Assert.Single(_f.Server.DeletedWorkflows);
    }

    // Sindri answers the delete with a 114 while the list still serves the workflow off: the pause form shows over a stale row
    private async Task<WorkflowsPageViewModel> PauseFormOverAStaleRow()
    {
        var page = await Opened(active: null);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-active");
        page.RequestDelete();
        await page.ConfirmDelete(Token);
        Assert.True(page.IsDeleteActiveForm);
        return page;
    }

    [Fact]
    public async Task Pause_after_a_114_on_a_stale_row_reads_the_list_again_and_pauses()
    {
        var page = await PauseFormOverAStaleRow();
        ServeState(active: 1);   // the list caught up since the 114

        await page.PauseFromDelete(Token);

        Assert.Equal([Slug], _f.Server.PausedWorkflows);   // it did nothing before: the row still said off (#4593)
    }

    [Fact]
    public async Task Pause_after_a_114_says_why_when_the_list_still_shows_the_workflow_off()
    {
        var page = await PauseFormOverAStaleRow();
        var reads = _f.Server.WorkflowsCalls;

        await page.PauseFromDelete(Token);

        Assert.Empty(_f.Server.PausedWorkflows);
        Assert.Equal((true, false), (page.IsDeleteActiveForm, page.IsDeleteOffForm));   // never the Delete form again: Sindri would answer 114 once more
        Assert.Equal(reads + 1, _f.Server.WorkflowsCalls);
        Assert.Equal("Sindri says Morning check is active, but the list still shows it off, so nothing was paused. Press Pause again in a moment.", page.DeleteNoteText);
    }

    [Fact]
    public async Task A_115_after_this_confirms_Pause_says_the_workflow_is_off_now()
    {
        var page = await Opened(active: 1);
        page.RequestDelete();
        ServeState(active: null);   // what the list says once the pause landed
        await page.PauseFromDelete(Token);
        Assert.True(page.IsDeleteOffForm);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");

        await page.ConfirmDelete(Token);

        // the person asked for a delete and got a pause: the refusal says what state that left (#4593)
        Assert.Equal("A run of Morning check is still going. Delete it after the run ends. It is off now.", page.DeleteConfirmText);
    }

    [Fact]
    public async Task A_115_on_a_workflow_that_was_already_off_does_not_say_it_is_off_now()
    {
        var page = await Opened(active: null);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        page.RequestDelete();

        await page.ConfirmDelete(Token);

        Assert.Equal("A run of Morning check is still going. Delete it after the run ends.", page.DeleteConfirmText);
    }

    [Fact]
    public async Task The_off_now_sentence_is_gone_when_the_confirm_opens_again()
    {
        var page = await Opened(active: 1);
        page.RequestDelete();
        ServeState(active: null);
        await page.PauseFromDelete(Token);
        page.CancelDelete();
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        page.RequestDelete();

        await page.ConfirmDelete(Token);

        Assert.Equal("A run of Morning check is still going. Delete it after the run ends.", page.DeleteConfirmText);   // this confirm paused nothing: the header's Off chip already says it
    }

    // an off workflow whose delete Sindri refused with the given 115 answer: the run form
    private async Task<WorkflowsPageViewModel> RunForm(RouteAnswer refusal)
    {
        var page = await Opened(active: null);
        _f.Server.DeleteWorkflowAnswer = refusal;
        page.RequestDelete();
        await page.ConfirmDelete(Token);
        Assert.True(page.IsDeleteInFlightForm);
        return page;
    }

    [Fact]
    public async Task Cancel_the_run_cancels_the_run_the_115_named_and_offers_the_delete_again()
    {
        var page = await RunForm(RouteAnswer.Problem("workflows-slug", "archive-in-flight"));
        Assert.Equal((true, "Cancel the run"), (page.CanCancelDeleteRun, page.DeleteCancelRunText));

        await page.CancelDeleteRun(Token);

        Assert.Equal([RunId], _f.Server.CancelledWorkflowRuns);
        Assert.Equal((true, true, false), (page.IsConfirmingDelete, page.IsDeleteOffForm, page.IsCancellingDeleteRun));
        Assert.Equal(("The run ended as succeeded.", false), (page.DeleteRunNewsText, page.HasDeleteNote));   // the runs golden serves that run as ended: Delete is on at once (#4659; the wait is in WorkflowsDeleteRunFormTests)
        Assert.Empty(_f.Server.DeletedWorkflows.Skip(1));   // the owner still presses Delete

        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Api("workflows-slug", "archived");
        await page.ConfirmDelete(Token);

        Assert.Equal((true, true, false), (page.IsList, page.HasDeletedNotice, page.HasDeleteRunNews));
    }

    [Fact]
    public async Task Cancel_the_run_on_a_run_that_already_ended_says_so_and_offers_the_delete_again()
    {
        var page = await RunForm(RouteAnswer.Problem("workflows-slug", "archive-in-flight"));
        _f.Server.CancelWorkflowRunAnswer = RouteAnswer.Problem("workflow-runs-run-cancel", "already-ended");

        await page.CancelDeleteRun(Token);

        Assert.Equal((true, "That run already ended, so there was nothing to cancel."), (page.IsDeleteOffForm, page.DeleteRunNewsText));
    }

    [Fact]
    public async Task A_cancel_that_is_refused_is_said_in_the_run_form_which_stays()
    {
        var page = await RunForm(RouteAnswer.Problem("workflows-slug", "archive-in-flight"));
        _f.Server.CancelWorkflowRunAnswer = RouteAnswer.Refused();

        await page.CancelDeleteRun(Token);

        Assert.Equal((true, true, false), (page.IsDeleteInFlightForm, page.CanCancelDeleteRun, page.HasDeleteRunNews));
        Assert.StartsWith("Couldn't cancel the run. ", page.DeleteNoteText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancel_the_run_is_off_with_Open_the_run_when_the_115_named_no_run()
    {
        var page = await RunForm(RouteAnswer.Problem(System.Net.HttpStatusCode.Conflict, "SND-GRAPH-115", "a run is still going"));

        await page.CancelDeleteRun(Token);

        Assert.Equal((false, false, true), (page.CanCancelDeleteRun, page.CanOpenDeleteRun, page.IsDeleteInFlightForm));
        Assert.Empty(_f.Server.CancelledWorkflowRuns);
        Assert.Equal("Sindri didn't say which run is going, so Open the run is off. Find the run in this workflow's runs.", page.DeleteNoteText);   // the one reason covers both buttons
    }

    // both workflows as the list serves them: active (1) or off (null)
    private void ServeStates(int? morning, int? weekly)
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = morning;
        list["workflows"]![1]!["activeRevision"] = weekly;
        _f.ServeList(list);
    }

    [Fact]
    public async Task A_stale_rows_list_read_that_lands_on_another_workflows_pause_form_pauses_nothing()
    {
        ServeStates(morning: null, weekly: 1);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-active");
        page.RequestDelete();
        await page.ConfirmDelete(Token);   // Morning check: the 114's pause form over a row that says off
        Assert.True(page.IsDeleteActiveForm);
        _f.Server.WorkflowsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pausing = page.PauseFromDelete(Token);   // its list read is on the way

        page.Back();
        await page.OpenWorkflow(Other, Token);
        page.RequestDelete();   // Weekly report is active: its own pause form
        _f.Server.WorkflowsGate.SetResult();
        await pausing;

        Assert.Empty(_f.Server.PausedWorkflows);   // the press was Morning check's: it never pauses the workflow opened since (#4593 review)
        Assert.Equal((Other, true, false, false), (page.Runs.Slug, page.IsDeleteActiveForm, page.IsDeleteOffForm, page.HasDeleteNote));
    }

    [Fact]
    public async Task A_pause_that_lands_on_another_workflows_pause_form_leaves_that_form_alone()
    {
        ServeStates(morning: 1, weekly: 1);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();
        _f.Server.WorkflowStateGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pausing = page.PauseFromDelete(Token);   // Morning check's pause is on the way

        page.Back();
        await page.OpenWorkflow(Other, Token);
        page.RequestDelete();   // Weekly report's pause form
        ServeStates(morning: null, weekly: null);   // the list read after the pause shows Weekly report off too (paused elsewhere meanwhile)
        _f.Server.WorkflowStateGate.SetResult();
        await pausing;

        Assert.Equal([Slug], _f.Server.PausedWorkflows);
        Assert.Equal((Other, true, false), (page.Runs.Slug, page.IsDeleteActiveForm, page.IsDeleteOffForm));   // not flipped to Delete by Morning check's answer (#4593 review)
    }
}
