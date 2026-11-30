using System.Net;
using Avalonia;
using Avalonia.Controls;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>
/// The Delete confirm's button row in the real page (#4681, #4682). One press turns a form into another in place, so where a button sits matters: the red Delete must
/// not show up under a button that was just pressed, or the second click of a double click deletes.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsDeleteFormFramesTests : FrameHost
{
    private void ServeMorningCheck(int? active)
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = active;
        Server.WorkflowsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
    }

    // morning-check, served active or off, opened on its runs
    private async Task<(Window Window, ShellViewModel Shell)> Opened(int? active)
    {
        ServeMorningCheck(active);
        Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        return (window, shell);
    }

    // the off workflow's delete is refused with the 115 golden, which names the run: the run form
    private async Task<(Window Window, ShellViewModel Shell)> RunForm()
    {
        Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        var (window, shell) = await Opened(active: null);
        shell.Workflows.RequestDelete();
        await shell.Workflows.ConfirmDelete(CancellationToken.None);
        await Until(window, () => Visible(window, "WorkflowDeleteOpenRun") && Visible(window, "WorkflowDeleteCancelRun"), "the confirm never showed the run form's two buttons");
        return (window, shell);
    }

    // where a shown button is, in the window
    private static Rect Place(Window window, string name)
    {
        Settle(window);
        var button = Named<Button>(window, name);
        Assert.True(button.IsEffectivelyVisible, name + " is not shown");
        var at = button.TranslatePoint(default, window) ?? throw new InvalidOperationException(name + " is not in the window.");
        return new Rect(at, button.Bounds.Size);
    }

    [Fact]
    public Task The_off_forms_Delete_is_not_where_Pause_was() => OnUi(async () =>
    {
        var (window, shell) = await Opened(active: 1);
        shell.Workflows.RequestDelete();
        await Until(window, () => Visible(window, "WorkflowDeletePause"), "the confirm never showed Pause");
        var pause = Place(window, "WorkflowDeletePause");

        ServeMorningCheck(active: null);
        await shell.Workflows.PauseFromDelete(CancellationToken.None);   // the first click of a double click on Pause
        await Until(window, () => Visible(window, "WorkflowDeleteYes"), "the confirm never showed Delete after the pause");
        var delete = Place(window, "WorkflowDeleteYes");

        Assert.True(Named<Button>(window, "WorkflowDeleteYes").IsEffectivelyEnabled);
        Assert.True(pause.Width > 0 && delete.Width > 0, "a button was not laid out");
        Assert.False(pause.Intersects(delete), "Delete shows where Pause was: the second click of a double click on Pause deletes the workflow (#4681)");
    });

    [Fact]
    public Task The_off_forms_Delete_is_not_where_Cancel_the_run_was() => OnUi(async () =>
    {
        var (window, shell) = await RunForm();
        var cancelRun = Place(window, "WorkflowDeleteCancelRun");

        Server.CancelWorkflowRunAnswer = RouteAnswer.Problem("workflow-runs-run-cancel", "already-ended");   // the run had ended: Delete is on at once
        await shell.Workflows.CancelDeleteRun(CancellationToken.None);
        await Until(window, () => Visible(window, "WorkflowDeleteYes"), "the confirm never showed Delete after the cancel");
        var delete = Place(window, "WorkflowDeleteYes");

        Assert.True(Named<Button>(window, "WorkflowDeleteYes").IsEffectivelyEnabled);
        Assert.True(cancelRun.Width > 0 && delete.Width > 0, "a button was not laid out");
        Assert.False(cancelRun.Intersects(delete), "Delete shows where Cancel the run was: the second click of a double click on it deletes the workflow");
    });
}
