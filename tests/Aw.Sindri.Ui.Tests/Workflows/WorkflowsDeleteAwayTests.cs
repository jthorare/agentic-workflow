using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// A delete whose answer is a refusal, or no answer, after its confirm was left (#4682): another workflow is open, or a run of the same one. The confirm that would say it is
/// gone, so the list's notice says it; the form on screen is left alone.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsDeleteAwayTests
{
    private const string Other = "weekly-report";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // both workflows served off; Morning check's delete is held on the way
    private async Task<(WorkflowsPageViewModel Page, Task Deleting)> Deleting()
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        _f.ServeList(list);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        _f.Server.DeleteWorkflowGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.RequestDelete();
        return (page, page.ConfirmDelete(Token));
    }

    private async Task Answer(Task deleting)
    {
        _f.Server.DeleteWorkflowGate!.SetResult();   // why: Deleting() set the gate
        await deleting;
    }

    [Fact]
    public async Task A_delete_refused_while_another_workflow_is_open_is_said_in_the_lists_notice()
    {
        var (page, deleting) = await Deleting();
        await page.OpenWorkflow(Other, Token);
        page.RequestDelete();   // Weekly report's own confirm
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Refused();

        await Answer(deleting);

        Assert.StartsWith("Couldn't delete Morning check. ", page.DeletedNoticeText, StringComparison.Ordinal);   // said nothing: the person never learned it was refused (#4682)
        Assert.True(page.DeletedNoticeNeedsAction);
        Assert.Equal((true, Other, true, false), (page.IsRuns, page.Runs.Slug, page.IsDeleteOffForm, page.HasDeleteNote));   // the other workflow's form is left alone
        page.Leave();
        Assert.Equal((true, true), (page.IsList, page.HasDeletedNotice));   // on the list, where it is read
    }

    [Fact]
    public async Task A_delete_that_got_no_answer_while_another_workflow_is_open_says_it_is_unsure_and_reads_the_list()
    {
        var (page, deleting) = await Deleting();
        await page.OpenWorkflow(Other, Token);
        var reads = _f.Server.WorkflowsCalls;
        _f.Server.GoDown();

        await Answer(deleting);

        Assert.StartsWith("Sindri didn't answer, so Morning check may have been deleted; check the list. ", page.DeletedNoticeText, StringComparison.Ordinal);
        Assert.True(page.DeletedNoticeNeedsAction);
        Assert.Equal(reads + 1, _f.Server.WorkflowsCalls);   // the delete may have applied
    }

    [Theory]
    [InlineData("archive-active", "Couldn't delete Morning check: it is active. Pause it, then delete it.")]
    [InlineData("archive-in-flight", "Couldn't delete Morning check: a run of it is still going. Delete it after the run ends.")]
    public async Task A_114_or_115_while_another_workflow_is_open_says_why_in_the_notice_and_opens_no_form(string scenario, string sentence)
    {
        var (page, deleting) = await Deleting();
        await page.OpenWorkflow(Other, Token);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", scenario);

        await Answer(deleting);

        Assert.Equal((sentence, true, false), (page.DeletedNoticeText, page.DeletedNoticeNeedsAction, page.IsConfirmingDelete));
    }

    [Theory]
    [InlineData("SND-GRAPH-008")]
    [InlineData("SND-GRAPH-011")]
    public async Task A_workflow_already_gone_while_another_is_open_says_so_and_reads_the_list(string code)
    {
        var (page, deleting) = await Deleting();
        await page.OpenWorkflow(Other, Token);
        var reads = _f.Server.WorkflowsCalls;
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem(HttpStatusCode.NotFound, code, "No such workflow.");

        await Answer(deleting);

        Assert.Equal(("Morning check was already deleted.", false, Other), (page.DeletedNoticeText, page.DeletedNoticeNeedsAction, page.Runs.Slug));
        Assert.Equal(reads + 1, _f.Server.WorkflowsCalls);
    }

    [Fact]
    public async Task A_delete_refused_after_a_run_of_the_same_workflow_was_opened_is_said_in_the_lists_notice()
    {
        var (page, deleting) = await Deleting();
        await page.OpenRun(RunId, Token);   // leaving the runs level closes the confirm
        Assert.False(page.IsConfirmingDelete);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Refused();

        await Answer(deleting);

        Assert.StartsWith("Couldn't delete Morning check. ", page.DeletedNoticeText, StringComparison.Ordinal);
        Assert.Equal((true, false), (page.IsRun, page.IsConfirmingDelete));
    }
}
