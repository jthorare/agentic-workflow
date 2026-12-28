using System.Net;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.Views.Controls;
using Aw.Sindri.Ui.Views.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// Headless view checks for refused Linear issue reads and refreshes (#5305): IssueNoteBar, IssueNoteRetry busy feedback, and keyboard focus after activating Retry.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class LinearIssueSheetReadRefusalViewTests : FrameHost
{
    private readonly Lazy<ThreadedCommentFixture> _fixture = new(() => new ThreadedCommentFixture());

    private ThreadedCommentFixture F => _fixture.Value;

    private async Task Shown(Func<Window, LinearIssueSheetViewModel, Task> body)
    {
        _ = await F.Opened(Token);
        var window = new Window { Width = 520, Height = 900, Content = new LinearIssueSheetView { DataContext = F.Edit.Sheet } };
        window.Show();
        try
        {
            Settle(window);
            await body(window, F.Edit.Sheet);
        }
        finally
        {
            window.Close();
        }
    }

    private static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public Task A_refused_refresh_shows_IssueNoteBar_and_clicking_IssueNoteRetry_clears_it_and_moves_focus() => OnUi(() => Shown(async (window, sheet) =>
    {
        F.Edit.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        await sheet.Refresh(LinearIssueEditFixture.Url, Token);
        Settle(window);

        var bar = Named<Control>(window, "IssueNoteBar");
        var note = Named<Border>(window, "IssueNote");
        var retry = Named<BusyButton>(window, "IssueNoteRetry");

        Assert.True(bar.IsEffectivelyVisible);
        Assert.True(note.IsEffectivelyVisible);
        Assert.True(retry.IsEffectivelyVisible);
        Assert.Equal("Views stalled at event 100 · SND-VIEW-001", AutomationProperties.GetName(note));

        _ = retry.Focus();
        await Until(window, () => retry.IsFocused, "IssueNoteRetry never took focus");

        var gate = F.Edit.Server.LinearIssueGate = Gate();
        F.Serve();
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        await Until(window, () => retry.IsBusy, "IssueNoteRetry never marked busy");

        gate.SetResult();
        await Until(window, () => !bar.IsEffectivelyVisible && !retry.IsBusy, "IssueNoteBar never hid after Retry");
        await Until(window, () => Named<TextBox>(window, "IssueTitleBox").IsFocused, "focus never moved to the sheet after IssueNoteRetry");
        Assert.True(Named<Control>(window, "IssueBody").IsEffectivelyVisible);
    }));

    [Fact]
    public Task A_bare_404_refresh_shows_IssueNoteBar_without_IssueNoteRetry() => OnUi(() => Shown(async (window, sheet) =>
    {
        F.Edit.Server.LinearIssueAnswer = new RouteAnswer(HttpStatusCode.NotFound, string.Empty);
        await sheet.Refresh(LinearIssueEditFixture.Url, Token);
        Settle(window);

        Assert.True(Named<Control>(window, "IssueNoteBar").IsEffectivelyVisible);
        Assert.True(Named<Border>(window, "IssueNote").IsEffectivelyVisible);
        Assert.False(Named<Button>(window, "IssueNoteRetry").IsEffectivelyVisible);
    }));

    [Fact]
    public Task Activating_IssueReadRetry_moves_focus_back_to_Retry_on_failure_and_to_the_sheet_on_success() => OnUi(() =>
    {
        F.Edit.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        return Shown(async (window, sheet) =>
        {
            var retry = Named<Button>(window, "IssueReadRetry");
            _ = retry.Focus();
            await Until(window, () => retry.IsFocused, "IssueReadRetry never took focus");

            F.Edit.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-CONTEXT-002", "context store is not ready");
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await Until(window, () => string.Equals(AutomationProperties.GetName(Named<Border>(window, "IssueProblemText")), "Context store is not ready · SND-CONTEXT-002", StringComparison.Ordinal) && retry.IsFocused,
                "focus never returned to IssueReadRetry after a second refusal");

            F.Serve();
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await Until(window, () => sheet.IsShown && Named<TextBox>(window, "IssueTitleBox").IsFocused, "focus never moved to the sheet after IssueReadRetry");
        });
    });

    [Fact]
    public Task A_Retry_on_a_failed_refresh_does_not_steal_focus_when_the_owner_moved_to_the_comment_box() => OnUi(() => Shown(async (window, sheet) =>
    {
        F.Edit.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        await sheet.Refresh(LinearIssueEditFixture.Url, Token);
        Settle(window);

        var bar = Named<Control>(window, "IssueNoteBar");
        var retry = Named<BusyButton>(window, "IssueNoteRetry");
        var commentBox = Named<TextBox>(window, "IssueCommentBox");

        var gate = F.Edit.Server.LinearIssueGate = Gate();
        F.Serve();
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => retry.IsBusy, "IssueNoteRetry never marked busy");

        _ = commentBox.Focus();
        await Until(window, () => commentBox.IsFocused, "comment box never took focus");

        gate.SetResult();
        await Until(window, () => !bar.IsEffectivelyVisible, "IssueNoteBar never hid after Retry");
        Settle(window);

        Assert.True(commentBox.IsFocused, "Retry stole focus from the comment box");
        Assert.False(Named<TextBox>(window, "IssueTitleBox").IsFocused);
    }));
}
