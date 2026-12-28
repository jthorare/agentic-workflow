using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>Pause after a 114 on a stale row (#4593) reads the list again; when it then pauses nothing, the note says the real reason (#4659): the read failed, another read took its place, or the row is gone.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsDeletePauseNoteTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Sindri answers the delete with a 114 while the list still serves Morning check off: the pause form shows over a stale row
    private async Task<WorkflowsPageViewModel> PauseFormOverAStaleRow()
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        _f.ServeList(list);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-active");
        page.RequestDelete();
        await page.ConfirmDelete(Token);
        Assert.True(page.IsDeleteActiveForm);
        return page;
    }

    [Fact]
    public async Task A_list_read_that_fails_is_what_the_note_says_not_that_the_list_shows_it_off()
    {
        var page = await PauseFormOverAStaleRow();
        _f.Server.GoDown();

        await page.PauseFromDelete(Token);

        Assert.Empty(_f.Server.PausedWorkflows);
        Assert.Equal((true, "Couldn't read the list again, so nothing was paused. Press Pause again."), (page.IsDeleteActiveForm, page.DeleteNoteText));
    }

    [Fact]
    public async Task A_workflow_that_left_the_list_is_what_the_note_says()
    {
        var page = await PauseFormOverAStaleRow();
        var list = Golden("workflows", "list-two");
        list["workflows"]!.AsArray().RemoveAt(0);   // deleted elsewhere meanwhile
        _f.ServeList(list);

        await page.PauseFromDelete(Token);

        Assert.Empty(_f.Server.PausedWorkflows);
        Assert.Equal("Morning check is no longer in the list, so there is nothing to pause. Close this.", page.DeleteNoteText);
    }

    [Fact]
    public async Task A_list_read_that_a_newer_read_replaced_is_what_the_note_says()
    {
        var page = await PauseFormOverAStaleRow();
        _f.Server.WorkflowsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pausing = page.PauseFromDelete(Token);   // its list read is on the way

        var newer = page.Retry(Token);   // a second read starts: the first one's answer is dropped
        _f.Server.WorkflowsGate.SetResult();
        await Task.WhenAll(pausing, newer);

        Assert.Empty(_f.Server.PausedWorkflows);
        Assert.Equal("Another read of the list took this one's place, so nothing was paused. Press Pause again.", page.DeleteNoteText);
    }

    [Fact]
    public async Task A_list_read_after_Pause_turns_the_confirm_to_Delete()
    {
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();
        Assert.True(page.IsDeleteActiveForm);

        var off = Golden("workflows", "list-two");
        off["workflows"]![0]!["activeRevision"] = null;
        _f.ServeList(off);

        static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = Gate();
        _f.Server.WorkflowsGate = first;
        var pausing = page.PauseFromDelete(Token);

        var second = Gate();
        _f.Server.WorkflowsGate = second;
        var newer = page.Retry(Token);

        first.SetResult();
        await pausing;
        second.SetResult();
        await newer;

        Assert.True(page.IsDeleteOffForm);
    }
}
