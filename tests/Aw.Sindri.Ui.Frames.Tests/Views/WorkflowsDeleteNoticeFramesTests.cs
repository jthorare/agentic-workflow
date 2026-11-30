using System.Net;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>
/// The Workflows list's notice after a delete, in the real page (#4545, #4593). Its two looks: quiet (a ✓ on the plain surface) when everything went, and the attention tint
/// with a "!" when resources stayed; the app-wide callout rule would tint both. Its box, text and close button by name. Where focus goes when the close button is pressed:
/// the button leaves with the notice, so focus moves to the page's New workflow, the header's, or the empty state's own when the last workflow was deleted.
/// The confirm's run form is here too: Open the run and Cancel the run are on only when the 115 answer named the run.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsDeleteNoticeFramesTests : FrameHost
{
    // morning-check, served off (the golden serves it active), opened on its runs
    private async Task<(Window Window, ShellViewModel Shell)> OpenedOff()
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        Server.WorkflowsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        return (window, shell);
    }

    // the workflow is deleted; the answer names what stayed. last: the list read after the delete is empty.
    private async Task<(Window Window, ShellViewModel Shell)> Deleted(string stayed, bool last = false)
    {
        Server.DeleteWorkflowAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"slug":"morning-check","archivedAt":"2026-01-01T00:00:00Z","runsKept":12,"bytesFreed":1200000,"resourcesStayed":{{stayed}}}""");
        var (window, shell) = await OpenedOff();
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

    [Fact]
    public Task Closing_the_notice_before_the_list_read_after_the_delete_lands_still_ends_on_the_empty_states_New_workflow() => OnUi(async () =>
    {
        Server.DeleteWorkflowAnswer = new RouteAnswer(HttpStatusCode.OK, """{"slug":"morning-check","archivedAt":"2026-01-01T00:00:00Z","runsKept":0,"bytesFreed":0,"resourcesStayed":[]}""");
        var (window, shell) = await OpenedOff();
        shell.Workflows.RequestDelete();
        Server.WorkflowsAnswer = RouteAnswer.Api("workflows", "list-empty");
        Server.WorkflowsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);   // the list read after the delete stays on the way
        var deleting = shell.Workflows.ConfirmDelete(CancellationToken.None);
        await Until(window, () => shell.Workflows.IsList && Visible(window, "WorkflowDeletedNoticeBox"), "the delete notice never showed on the list");

        await PressCloseFromTheKeyboard(window);
        await Until(window, () => HasFocus(window, "WorkflowsNewHeader"), "focus never reached the header's New workflow while the old rows still showed");
        Server.WorkflowsGate.SetResult();
        await deleting;

        // the read lands, the list is empty, the header's New workflow hides: the pick made at the click is made again (#4659)
        await Until(window, () => shell.Workflows.ShowsEmpty && HasFocus(window, "WorkflowsNew"), "focus was lost when the list read landed: the header's New workflow hid and the empty state's never took focus");
    });

    [Fact]
    public Task A_later_read_of_the_list_does_not_pull_focus_to_New_workflow_long_after_the_notice_was_closed() => OnUi(async () =>
    {
        var (window, shell) = await Deleted("[]");   // the list read after the delete has landed before the close
        await PressCloseFromTheKeyboard(window);
        await Until(window, () => HasFocus(window, "WorkflowsNewHeader"), "focus never reached the header's New workflow after the close");
        _ = window.FocusManager?.Focus(null, NavigationMethod.Unspecified, KeyModifiers.None);   // later the person clicks away: nothing has focus
        Settle(window);
        Assert.True(window.FocusManager?.GetFocusedElement() is null, "the test could not take focus off the New workflow button");

        await shell.Workflows.Retry(CancellationToken.None);   // an unrelated read of the list, any time later
        Settle(window);

        // the close's one-shot pick was for the list read that was on the way at the click; none was, so a later read must not move focus (#4682)
        Assert.True(window.FocusManager?.GetFocusedElement() is null, "a later list read pulled focus to New workflow: the close's handler was still listening");
    });

    private static Color Tint(string key) =>
        Application.Current is { } app && app.TryFindResource(key, app.ActualThemeVariant, out var value) && value is ISolidColorBrush brush ? brush.Color : throw new InvalidOperationException($"{key} is not a brush token");

    private static Color Colour(IBrush? brush) => brush is ISolidColorBrush solid ? solid.Color : default;

    // the notice's glyph: the one of "✓" and "!" that is drawn
    private static string Glyph(Border box) =>
        Assert.Single(
            box.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty),
            static g => string.Equals(g, "✓", StringComparison.Ordinal) || string.Equals(g, "!", StringComparison.Ordinal));

    [Fact]
    public Task A_notice_with_resources_that_stayed_takes_the_attention_tint_and_the_bang() => OnUi(async () =>
    {
        var (window, shell) = await Deleted("""["node:morning-check/a"]""");
        Settle(window);

        var box = Named<Border>(window, "WorkflowDeletedNoticeBox");
        Assert.True(shell.Workflows.DeletedNoticeNeedsAction);
        Assert.Equal((Tint("Brush.AttentionSoft"), Tint("Brush.Attention")), (Colour(box.Background), Colour(box.BorderBrush)));
        Assert.Equal("!", Glyph(box));
    });

    [Fact]
    public Task A_notice_with_nothing_left_behind_is_quiet_with_a_check() => OnUi(async () =>
    {
        var (window, shell) = await Deleted("[]");
        Settle(window);

        var box = Named<Border>(window, "WorkflowDeletedNoticeBox");
        Assert.False(shell.Workflows.DeletedNoticeNeedsAction);
        Assert.Equal((Tint("Brush.Surface2"), Tint("Brush.Hairline")), (Colour(box.Background), Colour(box.BorderBrush)));   // not the app-wide callout's attention tint
        Assert.NotEqual(Tint("Brush.AttentionSoft"), Tint("Brush.Surface2"));
        Assert.Equal("✓", Glyph(box));
    });

    [Fact]
    public Task The_notice_names_its_text_and_its_close_button() => OnUi(async () =>
    {
        var (window, shell) = await Deleted("""["node:morning-check/a"]""");

        var text = Named<Border>(window, "WorkflowDeletedNotice");
        Assert.StartsWith("Deleted Morning check. Its 12 runs are kept. 1.2 MB freed. These resources stayed: node:morning-check/a.", shell.Workflows.DeletedNoticeText, StringComparison.Ordinal);
        Assert.Equal(shell.Workflows.DeletedNoticeText, AutomationProperties.GetName(text));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(text));
        var close = Named<Button>(window, "WorkflowDeletedDismiss");
        Assert.True(close.IsEffectivelyVisible);
        Assert.Equal("Dismiss", AutomationProperties.GetName(close));
        Assert.Equal("WorkflowDeletedDismiss", AutomationProperties.GetAutomationId(close));
    });

    // the delete is refused with the given 115 answer, so the confirm shows the run form
    private async Task<Window> RunForm(RouteAnswer refusal)
    {
        Server.DeleteWorkflowAnswer = refusal;
        var (window, shell) = await OpenedOff();
        shell.Workflows.RequestDelete();
        await shell.Workflows.ConfirmDelete(CancellationToken.None);
        await Until(window, () => Visible(window, "WorkflowDeleteOpenRun") && Visible(window, "WorkflowDeleteCancelRun"), "the confirm never showed the run form's two buttons");
        return window;
    }

    [Fact]
    public Task The_run_forms_buttons_are_on_when_the_115_named_the_run() => OnUi(async () =>
    {
        var window = await RunForm(RouteAnswer.Problem("workflows-slug", "archive-in-flight"));

        Assert.Equal((true, true), (Named<Button>(window, "WorkflowDeleteOpenRun").IsEffectivelyEnabled, Named<Button>(window, "WorkflowDeleteCancelRun").IsEffectivelyEnabled));
        Assert.Equal("Open the run", AutomationProperties.GetName(Named<Button>(window, "WorkflowDeleteOpenRun")));
        Assert.Equal("Cancel the run", AutomationProperties.GetName(Named<Button>(window, "WorkflowDeleteCancelRun")));
        Assert.Equal("Close", AutomationProperties.GetName(Named<Button>(window, "WorkflowDeleteCancel")));   // not a second "Cancel" beside it (#4659)
        Assert.False(Visible(window, "WorkflowDeleteNote"));
    });

    [Fact]
    public Task The_run_forms_buttons_are_off_and_the_note_says_why_when_the_115_named_no_run() => OnUi(async () =>
    {
        var window = await RunForm(RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-GRAPH-115", "a run is still going"));

        Assert.Equal((false, false), (Named<Button>(window, "WorkflowDeleteOpenRun").IsEffectivelyEnabled, Named<Button>(window, "WorkflowDeleteCancelRun").IsEffectivelyEnabled));
        Assert.True(Visible(window, "WorkflowDeleteNote"));
        Assert.StartsWith("Sindri didn't say which run is going", AutomationProperties.GetName(Named<Border>(window, "WorkflowDeleteNote")), StringComparison.Ordinal);
    });
}
