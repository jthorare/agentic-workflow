using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>The Delete confirm's run form, second round (#4659): its Close, and Cancel the run, which holds Delete until the run has ended.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsDeleteRunFormTests
{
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

    [Fact]
    public async Task The_run_forms_first_button_reads_Close_and_the_other_forms_read_Cancel()
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        _f.ServeList(list);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();
        Assert.Equal("Cancel", page.DeleteCancelText);

        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        await page.ConfirmDelete(Token);

        Assert.Equal((true, "Close", "Cancel the run"), (page.IsDeleteInFlightForm, page.DeleteCancelText, page.DeleteCancelRunText));   // one cancel in the row, not two (#4659)
    }

    [Fact]
    public async Task Cancel_the_run_holds_Delete_until_the_run_has_ended()
    {
        var page = await RunForm();
        ServeRunAs("waiting");   // the cancel is accepted, the run has not stopped yet

        await page.CancelDeleteRun(Token);

        Assert.Equal((true, false, "Cancel sent. Waiting for the run to end."), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
        await page.ConfirmDelete(Token);   // a press now would only get the 115 again, and a second cancel after it (#4659)
        Assert.Equal((1, 1), (_f.Server.DeletedWorkflows.Count, _f.Server.CancelledWorkflowRuns.Count));

        ServeRunAs("cancelled");
        await page.Show(Url, Token);   // what the page does when the event stream says a run moved

        Assert.Equal((true, true, "The run was cancelled."), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
    }

    [Fact]
    public async Task A_run_that_ended_another_way_after_the_cancel_says_how_and_turns_Delete_on()
    {
        var page = await RunForm();
        ServeRunAs("failed");

        await page.CancelDeleteRun(Token);

        Assert.Equal((true, true, "The run ended as failed."), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
    }

    [Fact]
    public async Task Delete_stays_held_when_the_confirm_is_closed_and_opened_again_before_the_run_ended()
    {
        var page = await RunForm();
        ServeRunAs("waiting");
        await page.CancelDeleteRun(Token);

        page.CancelDelete();
        page.RequestDelete();

        Assert.Equal((true, false, "Cancel sent. Waiting for the run to end."), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
    }

    [Fact]
    public async Task Close_or_Esc_while_the_cancel_is_on_the_way_keeps_the_form_until_the_answer()
    {
        var page = await RunForm();
        ServeRunAs("waiting");
        _f.Server.CancelWorkflowRunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelling = page.CancelDeleteRun(Token);

        page.CancelDelete();

        Assert.Equal((true, true, false), (page.IsConfirmingDelete, page.IsCancellingDeleteRun, page.CanCloseDelete));   // the run is being cancelled: the form stays to say what came of it (#4659)
        _f.Server.CancelWorkflowRunGate.SetResult();
        await cancelling;
        Assert.Equal((true, true, "Cancel sent. Waiting for the run to end."), (page.IsDeleteOffForm, page.CanCloseDelete, page.DeleteRunNewsText));
    }

    private void ServeMorningCheck(int? active)
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = active;
        _f.ServeList(list);
    }

    [Fact]
    public async Task It_is_off_now_goes_when_the_headers_Activate_turns_the_workflow_on_again()
    {
        ServeMorningCheck(active: 1);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();
        ServeMorningCheck(active: null);
        await page.PauseFromDelete(Token);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        await page.ConfirmDelete(Token);
        Assert.EndsWith(" It is off now.", page.DeleteConfirmText, StringComparison.Ordinal);

        ServeMorningCheck(active: 1);
        var shown = new List<string>();   // what the view reads each time it is told the sentence changed: a bound text only follows a change it is told about
        page.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(WorkflowsPageViewModel.DeleteConfirmText), StringComparison.Ordinal))
            {
                shown.Add(page.DeleteConfirmText);
            }
        };
        await page.Activate(Token);   // the header's Activate is beside the open form

        Assert.Equal([Slug], _f.Server.ActivatedWorkflows);
        Assert.NotEmpty(shown);
        Assert.Equal("A run of Morning check is still going. Delete it after the run ends.", shown[^1]);   // the form on screen follows the row, not only the property (#4682)
        Assert.Equal("A run of Morning check is still going. Delete it after the run ends.", page.DeleteConfirmText);   // it is on again: the sentence would be false (#4659)
    }

    [Fact]
    public async Task A_cancel_that_got_no_answer_says_it_is_unsure_as_Pause_and_Delete_do()
    {
        var page = await RunForm();
        _f.Server.GoDown();

        await page.CancelDeleteRun(Token);

        Assert.StartsWith("Sindri didn't answer, so the cancel may have been sent; check the run before you press again. ", page.DeleteNoteText, StringComparison.Ordinal);   // not "Couldn't cancel": it may have (#4659)
        Assert.Equal((true, true), (page.IsDeleteInFlightForm, page.CanCancelDeleteRun));
    }

    [Fact]
    public async Task A_second_press_of_Pause_in_the_delete_form_sends_one_pause_and_deletes_nothing()
    {
        ServeMorningCheck(active: 1);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();
        _f.Server.WorkflowStateGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = page.PauseFromDelete(Token);

        await page.PauseFromDelete(Token);   // the double press: the first pause is still on the way

        Assert.Equal([Slug], _f.Server.PausedWorkflows);
        Assert.True(page.IsDeleteActiveForm);
        ServeMorningCheck(active: null);
        _f.Server.WorkflowStateGate.SetResult();
        await first;

        Assert.Equal([Slug], _f.Server.PausedWorkflows);
        Assert.Empty(_f.Server.DeletedWorkflows);   // the second press was a Pause press: it never reaches Delete (#4681)
        Assert.True(page.IsDeleteOffForm);
    }
}
