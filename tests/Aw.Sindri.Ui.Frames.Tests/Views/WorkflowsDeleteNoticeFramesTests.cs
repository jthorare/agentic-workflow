using System.Net;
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
/// The Workflows list's notice after a delete, in the real page (#4545, #4593): where focus goes when its close button is pressed. The button leaves with the notice, so focus
/// moves to the page's New workflow: the header's, or the empty state's own when the last workflow was deleted (the header's is hidden then).
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsDeleteNoticeFramesTests : FrameHost
{
    // morning-check, served off, is opened and deleted; the answer names what stayed. last: the list read after the delete is empty.
    private async Task<(Window Window, ShellViewModel Shell)> Deleted(string stayed, bool last = false)
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        Server.WorkflowsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        Server.DeleteWorkflowAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"slug":"morning-check","archivedAt":"2026-01-01T00:00:00Z","runsKept":12,"bytesFreed":1200000,"resourcesStayed":{{stayed}}}""");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        shell.Workflows.RequestDelete();
        if (last)
        {
            Server.WorkflowsAnswer = RouteAnswer.Api("workflows", "list-empty");
        }

        await shell.Workflows.ConfirmDelete(CancellationToken.None);
        await Until(window, () => shell.Workflows.IsList && Visible(window, "WorkflowDeletedNoticeBox"), "the delete notice never showed on the list");
        return (window, shell);
    }

    private static async Task PressCloseFromTheKeyboard(Window window)
    {
        var close = Named<Button>(window, "WorkflowDeletedDismiss");
        Assert.True(close.Focus(NavigationMethod.Tab));
        close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !Visible(window, "WorkflowDeletedNoticeBox"), "the notice never closed");
    }

    private static bool HasFocus(Window window, string name) => ReferenceEquals(window.FocusManager?.GetFocusedElement(), Named<Button>(window, name));

    [Fact]
    public Task Closing_the_notice_puts_focus_on_the_headers_New_workflow_while_workflows_are_left() => OnUi(async () =>
    {
        var (window, _) = await Deleted("[]");

        await PressCloseFromTheKeyboard(window);

        await Until(window, () => HasFocus(window, "WorkflowsNewHeader"), "focus never reached the header's New workflow after the close");
    });

    [Fact]
    public Task Closing_the_notice_after_the_last_workflow_was_deleted_puts_focus_on_the_empty_states_New_workflow() => OnUi(async () =>
    {
        var (window, shell) = await Deleted("[]", last: true);
        await Until(window, () => shell.Workflows.ShowsEmpty && Visible(window, "WorkflowsNew") && !Visible(window, "WorkflowsNewHeader"), "the empty state never showed its own New workflow");

        await PressCloseFromTheKeyboard(window);

        // the header's New workflow is hidden in the empty state, so focusing it did nothing and focus left with the close button (#4593)
        await Until(window, () => HasFocus(window, "WorkflowsNew"), "focus was lost with the close button: it never reached the empty state's New workflow");
    });
}
