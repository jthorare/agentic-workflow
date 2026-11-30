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
}
