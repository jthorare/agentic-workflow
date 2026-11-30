using System.Net;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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

    // the runs as served from now on, with the 115's run (the last row of the golden) in the given status
    private void ServeRunAs(string status)
    {
        var runs = Golden("workflows-slug-runs", "list-three");
        runs["runs"]![2]!["status"] = status;
        Server.WorkflowRunsAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, runs.ToJsonString());
    }

    [Fact]
    public Task The_Delete_form_that_waits_for_a_cancelled_run_shows_Open_the_run_and_it_opens_the_run() => OnUi(async () =>
    {
        var (window, shell) = await RunForm();
        ServeRunAs("waiting");   // the cancel is accepted, the run has not stopped

        await shell.Workflows.CancelDeleteRun(CancellationToken.None);
        await Until(window, () => Visible(window, "WorkflowDeleteYes") && Visible(window, "WorkflowDeleteRunNews"), "the Delete form never came back after the cancel");

        // Delete is held while the run goes, so the form keeps the way to the run (#4682); Cancel the run is not offered twice
        Assert.Equal("Cancel sent. Waiting for the run to end.", AutomationProperties.GetName(Named<Border>(window, "WorkflowDeleteRunNews")));
        Assert.False(Named<Button>(window, "WorkflowDeleteYes").IsEffectivelyEnabled);
        Assert.False(Visible(window, "WorkflowDeleteCancelRun"));
        var open = Named<Button>(window, "WorkflowDeleteOpenRun");
        Assert.Equal((true, true), (open.IsEffectivelyVisible, open.IsEffectivelyEnabled));
        Assert.Equal("Open the run", AutomationProperties.GetName(open));
        Assert.False(Place(window, "WorkflowDeleteOpenRun").Intersects(Place(window, "WorkflowDeleteYes")), "Open the run and Delete are drawn over each other");

        open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        await Until(window, () => shell.Workflows.IsRun && string.Equals(shell.Workflows.Run.Id, RunId, StringComparison.Ordinal), "Open the run never opened the cancelled run");
    });

    [Fact]
    public Task A_refused_cancel_leaves_focus_on_Cancel_the_run_so_Esc_still_reaches_the_confirm() => OnUi(async () =>
    {
        var (window, shell) = await RunForm();
        Server.CancelWorkflowRunAnswer = RouteAnswer.Refused();
        Server.CancelWorkflowRunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelRun = Named<Button>(window, "WorkflowDeleteCancelRun");
        Assert.True(cancelRun.Focus(NavigationMethod.Tab));

        cancelRun.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // a keyboard press: the button has focus and goes off while its call is on the way
        await Until(window, () => !cancelRun.IsEffectivelyEnabled, "Cancel the run never went off while its call was on the way");
        Server.CancelWorkflowRunGate.SetResult();
        await Until(window, () => Visible(window, "WorkflowDeleteNote") && cancelRun.IsEffectivelyEnabled, "the refusal never showed in the run form");

        // the form stays, so focus must still be in it: with none, Esc and Tab no longer reach the confirm (#4682)
        Assert.True(shell.Workflows.IsDeleteInFlightForm);
        await Until(window, () => ReferenceEquals(window.FocusManager?.GetFocusedElement(), cancelRun), "focus was lost when Cancel the run went off: after the refusal nothing in the confirm has focus");
    });
}
