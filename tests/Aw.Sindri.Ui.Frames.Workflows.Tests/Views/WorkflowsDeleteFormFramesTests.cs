using System.Globalization;
using System.Net;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>
/// The Delete confirm's button row in the real page (#4681, #4682). One press turns a form into another in place, so where a button sits matters: the red Delete must
/// not show up under a button that was just pressed, or the second click of a double click deletes. Delete sits at the confirm's right edge (#4694). The place
/// tests compare x ranges only, hold under the headless font and under Skia (AW_UI_FRAMES=1), and run at 1280 wide and at the narrowest window the app allows.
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

    // morning-check, served active or off, opened on its runs in a window of the given width
    private async Task<(Window Window, ShellViewModel Shell)> Opened(int? active, double width = 1280)
    {
        ServeMorningCheck(active);
        Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var (window, shell) = await Connected(width: width, height: 900);
        Assert.True(Math.Abs(window.Bounds.Width - width) < 0.5, string.Create(CultureInfo.InvariantCulture, $"the window is {window.Bounds.Width:0.#} wide, not the {width:0.#} the test asked for"));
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

    private static readonly string[] _leftGroupNames = ["WorkflowDeleteCancel", "WorkflowDeletePause", "WorkflowDeleteOpenRun", "WorkflowDeleteCancelRun"];

    // The lane measures text with the headless stand-in font unless AW_UI_FRAMES=1 turns Skia on, so a button here is not as wide as in the app. With realWidths the
    // left group's buttons get the widths the app gives them at 1.5x text size: 1.5 times the 13 px Inter widths at 1x (Cancel / Close 57, "Pausing…" 80,
    // Open the run 102, Cancel the run 111). The row is then as wide as it gets on screen whatever font measures it: Close + Open the run + Cancel the run are 422
    // wide with their gaps. Delete (62 at 1x) gets its 1.5x width too, 93, so its left edge is as far left as it gets. The app's own text size stops at 1.3x
    // (TextScale.Max), so 1.5x is wider than any row the app can draw.
    private static void WidenToTheApps(Window window, bool realWidths)
    {
        if (realWidths)
        {
            Named<Button>(window, "WorkflowDeleteCancel").MinWidth = 86;
            Named<Button>(window, "WorkflowDeletePause").MinWidth = 120;
            Named<Button>(window, "WorkflowDeleteOpenRun").MinWidth = 153;
            Named<Button>(window, "WorkflowDeleteCancelRun").MinWidth = 167;
            Named<Button>(window, "WorkflowDeleteYes").MinWidth = 93;
        }
    }

    // the x range, in the window, of every button the form shows beside Delete
    private static List<(string Name, double Left, double Right)> LeftGroup(Window window)
    {
        var shown = new List<(string Name, double Left, double Right)>();
        foreach (var name in _leftGroupNames.Where(n => Visible(window, n)))
        {
            var place = Place(window, name);
            shown.Add((name, place.X, place.Right));
        }

        return shown;
    }

    // The confirm's inner right edge, in the window: the right edge of the panel's content, inside the panel's own inset. The button row ends there.
    private static double ConfirmInnerRight(Window window)
    {
        Settle(window);
        var content = Named<Border>(window, "WorkflowDeleteConfirm").Child ?? throw new InvalidOperationException("The Delete confirm has no content.");
        var right = content.TranslatePoint(new Point(x: content.Bounds.Width, y: 0), window) ?? throw new InvalidOperationException("The Delete confirm is not in the window.");
        return right.X;
    }

    private static double DeleteLeft(Window window) => Place(window, "WorkflowDeleteYes").X;

    // x ranges only: the rows above the buttons differ from form to form, so a different y proves nothing about a second click
    private static void EndsBeforeDelete(List<(string Name, double Left, double Right)> group, double deleteLeft, string form)
    {
        foreach (var (name, left, right) in group)
        {
            Assert.True(right <= deleteLeft, string.Create(CultureInfo.InvariantCulture, $"{form}: {name} is at x {left:0.#} to {right:0.#}, past Delete's left edge at x {deleteLeft:0.#}: the second click of a double click there lands on Delete (#4681)"));
        }
    }

    private static void DeleteStays(double was, double now, string form) =>
        Assert.True(Math.Abs(was - now) < 0.5, string.Create(CultureInfo.InvariantCulture, $"{form}: Delete's left edge is at x {now:0.#}; it was at x {was:0.#} in the Delete form before, so it moves from form to form"));

    [Theory]
    [InlineData(true, 1280.0)]
    [InlineData(false, 1280.0)]
    [InlineData(true, UiPreferences.MinWidth)]
    [InlineData(false, UiPreferences.MinWidth)]
    public Task Delete_is_past_every_button_of_the_pause_form_and_the_run_form_and_stays_there_when_the_run_had_ended(bool realWidths, double width) => OnUi(async () =>
    {
        var (window, shell) = await Opened(active: 1, width);
        WidenToTheApps(window, realWidths);
        shell.Workflows.RequestDelete();
        await Until(window, () => Visible(window, "WorkflowDeletePause"), "the confirm never showed Pause");
        var pauseForm = LeftGroup(window);

        ServeMorningCheck(active: null);
        await shell.Workflows.PauseFromDelete(CancellationToken.None);   // the first click of a double click on Pause
        await Until(window, () => Visible(window, "WorkflowDeleteYes"), "the confirm never showed Delete after the pause");
        var delete = DeleteLeft(window);
        EndsBeforeDelete(pauseForm, delete, "the pause form");
        EndsBeforeDelete(LeftGroup(window), delete, "the Delete form after Pause");

        Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        await shell.Workflows.ConfirmDelete(CancellationToken.None);
        await Until(window, () => Visible(window, "WorkflowDeleteOpenRun") && Visible(window, "WorkflowDeleteCancelRun"), "the confirm never showed the run form's two buttons");
        EndsBeforeDelete(LeftGroup(window), delete, "the run form");

        Server.CancelWorkflowRunAnswer = RouteAnswer.Problem("workflow-runs-run-cancel", "already-ended");   // the run had ended: Delete is on at once, where Cancel the run was pressed
        await shell.Workflows.CancelDeleteRun(CancellationToken.None);
        await Until(window, () => Visible(window, "WorkflowDeleteYes"), "the confirm never showed Delete after the cancel");
        Assert.True(Named<Button>(window, "WorkflowDeleteYes").IsEffectivelyEnabled);
        DeleteStays(delete, DeleteLeft(window), "the Delete form after a run that had ended");
        EndsBeforeDelete(LeftGroup(window), delete, "the Delete form after a run that had ended");
    });

    [Theory]
    [InlineData(true, 1280.0)]
    [InlineData(false, 1280.0)]
    [InlineData(true, UiPreferences.MinWidth)]
    [InlineData(false, UiPreferences.MinWidth)]
    public Task Delete_is_past_every_button_of_the_run_form_and_stays_there_while_it_waits_for_the_run(bool realWidths, double width) => OnUi(async () =>
    {
        var (window, shell) = await Opened(active: null, width);
        WidenToTheApps(window, realWidths);
        shell.Workflows.RequestDelete();
        await Until(window, () => Visible(window, "WorkflowDeleteYes"), "the confirm never showed Delete");
        var delete = DeleteLeft(window);
        EndsBeforeDelete(LeftGroup(window), delete, "the Delete form");

        Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        await shell.Workflows.ConfirmDelete(CancellationToken.None);
        await Until(window, () => Visible(window, "WorkflowDeleteOpenRun") && Visible(window, "WorkflowDeleteCancelRun"), "the confirm never showed the run form's two buttons");
        EndsBeforeDelete(LeftGroup(window), delete, "the run form");

        ServeRunAs("waiting");   // the cancel is accepted, the run has not stopped: Delete shows again, off, with Open the run beside Cancel
        await shell.Workflows.CancelDeleteRun(CancellationToken.None);
        await Until(window, () => Visible(window, "WorkflowDeleteYes") && Visible(window, "WorkflowDeleteOpenRun"), "the Delete form never came back after the cancel");
        DeleteStays(delete, DeleteLeft(window), "the Delete form that waits for the run");
        EndsBeforeDelete(LeftGroup(window), delete, "the Delete form that waits for the run");
    });

    // Delete is at the right edge of the confirm (#4694): a place that looks meant, and still one fixed place that no button of the left group reaches.
    // 1000 is the narrowest window the app allows (Size.WindowMinWidth, UiPreferences.MinWidth).
    [Theory]
    [InlineData(UiPreferences.MinWidth)]
    [InlineData(1280.0)]
    public Task Delete_ends_at_the_right_edge_of_the_confirm(double width) => OnUi(async () =>
    {
        var (window, shell) = await Opened(active: null, width);
        shell.Workflows.RequestDelete();
        await Until(window, () => Visible(window, "WorkflowDeleteYes"), "the confirm never showed Delete");

        var delete = Place(window, "WorkflowDeleteYes");
        var edge = ConfirmInnerRight(window);

        Assert.True(Math.Abs(delete.Right - edge) <= 1, string.Create(CultureInfo.InvariantCulture, $"at {width:0.#} wide Delete is at x {delete.X:0.#} to {delete.Right:0.#}; the confirm's inner right edge is at x {edge:0.#}, so Delete is not right-aligned to it"));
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
