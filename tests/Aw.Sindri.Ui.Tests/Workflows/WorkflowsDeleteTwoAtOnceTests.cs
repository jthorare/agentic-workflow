using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>Two workflows' deletes or run cancels on the way at once (#4659): the second answer keeps the first one's notice, and one workflow's "Cancelling…" is not the other's.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsDeleteTwoAtOnceTests
{
    private const string Other = "weekly-report";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // both workflows served off, Morning check opened
    private async Task<WorkflowsPageViewModel> OpenedBothOff()
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        _f.ServeList(list);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        return page;
    }

    private static RouteAnswer Archived(string slug, string stayed) =>
        new(HttpStatusCode.OK, $$"""{"slug":"{{slug}}","archivedAt":"2026-01-01T00:00:00Z","runsKept":0,"bytesFreed":0,"resourcesStayed":{{stayed}}}""");

    [Fact]
    public async Task A_second_deletes_plain_notice_is_added_under_the_first_ones_resources_stayed_notice()
    {
        var page = await OpenedBothOff();
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.DeleteWorkflowGate = first;
        page.RequestDelete();
        var morning = page.ConfirmDelete(Token);   // Morning check's delete is on the way
        await page.OpenWorkflow(Other, Token);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.DeleteWorkflowGate = second;
        page.RequestDelete();
        var weekly = page.ConfirmDelete(Token);   // and Weekly report's

        _f.Server.DeleteWorkflowAnswer = Archived(Slug, """["node:morning-check/a"]""");
        first.SetResult();
        await morning;
        var stayed = page.DeletedNoticeText;
        _f.Server.DeleteWorkflowAnswer = Archived(Other, "[]");
        second.SetResult();
        await weekly;

        Assert.StartsWith("Deleted Morning check. These resources stayed: node:morning-check/a.", stayed, StringComparison.Ordinal);
        Assert.Equal(stayed + "\nDeleted Weekly report.", page.DeletedNoticeText);   // the later answer overwrote it, attention look and all (#4659)
        Assert.True(page.DeletedNoticeNeedsAction);
    }

    [Fact]
    public async Task A_second_deletes_resources_stayed_notice_goes_above_the_first_ones_plain_notice()
    {
        var page = await OpenedBothOff();
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.DeleteWorkflowGate = first;
        page.RequestDelete();
        var morning = page.ConfirmDelete(Token);
        await page.OpenWorkflow(Other, Token);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.DeleteWorkflowGate = second;
        page.RequestDelete();
        var weekly = page.ConfirmDelete(Token);

        _f.Server.DeleteWorkflowAnswer = Archived(Slug, "[]");
        first.SetResult();
        await morning;
        _f.Server.DeleteWorkflowAnswer = Archived(Other, """["workflow:weekly-report"]""");
        second.SetResult();
        await weekly;

        Assert.StartsWith("Deleted Weekly report. These resources stayed: workflow:weekly-report.", page.DeletedNoticeText, StringComparison.Ordinal);
        Assert.EndsWith("\nDeleted Morning check.", page.DeletedNoticeText, StringComparison.Ordinal);
        Assert.True(page.DeletedNoticeNeedsAction);
    }

    private static RouteAnswer RunGoing(string run) =>
        new(HttpStatusCode.Conflict, $$"""{"type":"about:blank","title":"SND-GRAPH-115","status":409,"detail":"a run is still going","runId":"{{run}}","traceId":"<trace>"}""");

    [Fact]
    public async Task One_workflows_cancel_on_the_way_does_not_turn_off_another_workflows_Cancel_the_run()
    {
        var page = await OpenedBothOff();
        _f.Server.DeleteWorkflowAnswer = RunGoing(RunId);
        page.RequestDelete();
        await page.ConfirmDelete(Token);
        _f.Server.CancelWorkflowRunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelling = page.CancelDeleteRun(Token);   // Morning check's run is being cancelled

        await page.OpenWorkflow(Other, Token);
        _f.Server.DeleteWorkflowAnswer = RunGoing("weekly-report@1:1");
        page.RequestDelete();
        await page.ConfirmDelete(Token);

        Assert.Equal((true, "Cancel the run", true), (page.IsDeleteInFlightForm, page.DeleteCancelRunText, page.CanCancelDeleteRun));   // not "Cancelling…": that is the other run's (#4659)
        _f.Server.CancelWorkflowRunGate.SetResult();
        await cancelling;
        Assert.Equal((true, "weekly-report@1:1", false), (page.IsDeleteInFlightForm, page.DeleteRunId, page.HasDeleteNote));   // the other answer left this form alone
    }
}
