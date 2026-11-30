using Aw.Kernel.Testing;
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
}
