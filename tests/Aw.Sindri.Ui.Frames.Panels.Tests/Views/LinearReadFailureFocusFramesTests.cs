using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Panels.Tests.Views;

/// <summary>Work > Linear in the window after a failed read (#5259): a failed "Show more" brings its line into reach, and a Retry that works doesn't drop the keyboard focus.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearReadFailureFocusFramesTests : FrameHost
{
    private static readonly RouteAnswer _failed = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-LEDGER-002", "the ledger is busy");

    private static void Press(Window window, string button)
    {
        var pressed = Named<Button>(window, button);
        _ = pressed.Focus(NavigationMethod.Tab);
        pressed.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
    }

    [Fact]
    public Task A_failed_Show_more_moves_focus_to_the_lines_Retry_and_a_Retry_that_works_moves_it_to_the_first_row() => OnUi(async () =>
    {
        var (window, shell, down) = await OpenPaged();
        down(true);

        Press(window, "LinearShowMore");

        await Until(window, () => Named<Button>(window, "LinearReadRetry").IsFocused, "the line's Retry never got focus");
        down(false);

        Press(window, "LinearReadRetry");

        await Until(window, () => !shell.Linear.ShowsReadProblem && Named<Button>(window, "LinearRowTitle").IsFocused, "focus was dropped after Retry");
    });

    private static ComboBox Elsewhere(Window window) => Named<Control>(window, "LinearFilterBar").GetVisualDescendants().OfType<ComboBox>().First();

    // A list of 60 with three rows loaded; the returned action says whether the next list reads fail.
    private async Task<(ShellWindow, ShellViewModel, Action<bool>)> OpenPaged()
    {
        var first = JsonNode.Parse(GoldenFiles.Api("linear-issues", "mine"))!; // why: the golden is a JSON document
        (first["next"], first["total"]) = ("cursor-1", 60);
        var page = new RouteAnswer(HttpStatusCode.OK, first.ToJsonString());
        first["next"] = null;
        var last = new RouteAnswer(HttpStatusCode.OK, first.ToJsonString());
        var teams = RouteAnswer.Api("linear-issues", "teams-page2");
        var down = false;
        Server.LinearIssuesFor = query => down ? _failed : string.Equals(query.Group, "teams", StringComparison.Ordinal) ? teams : query.After is null ? page : last;
        var (window, shell) = await Connected(width: 1280, height: 500);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => shell.Linear.HasMore && Visible(window, "LinearShowMore"), "no Show more");
        return (window, shell, fail => down = fail);
    }

    // The paged list with the lookups of every team failing, and the focus on that line's Retry.
    private async Task<(ShellWindow, ShellViewModel, Action<bool>)> OpenWithFocusOnChoicesRetry()
    {
        Server.LinearLookupsFor = static _ => _failed;
        var (window, shell, down) = await OpenPaged();
        await Until(window, () => Visible(window, "LinearChoicesRetry"), "no choices line");
        _ = Named<Button>(window, "LinearChoicesRetry").Focus(NavigationMethod.Tab);
        return (window, shell, down);
    }

    // Presses the button while the list read waits, moves focus elsewhere as somebody would, then lets the answer in.
    private async Task PressThenLeave(Window window, string button, Func<bool> answered)
    {
        var gate = Server.LinearIssuesGate = new TaskCompletionSource();
        Press(window, button);
        var elsewhere = Elsewhere(window);
        _ = elsewhere.Focus(NavigationMethod.Tab);
        Server.LinearIssuesGate = null;
        gate.SetResult();
        await Until(window, answered, "the late answer never came");
        Settle(window);
        Assert.True(elsewhere.IsKeyboardFocusWithin, "the late answer took the focus");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_slow_Show_more_leaves_the_focus_where_the_person_went(bool fails) => OnUi(async () =>
    {
        var (window, shell, down) = await OpenPaged();
        down(fails);

        await PressThenLeave(window, "LinearShowMore", () => fails ? shell.Linear.ShowsReadProblem : !shell.Linear.HasMore);
    });

    [Fact]
    public Task A_slow_Retry_leaves_the_focus_where_the_person_went() => OnUi(async () =>
    {
        var (window, shell, down) = await OpenPaged();
        down(true);
        Press(window, "LinearShowMore");
        await Until(window, () => Named<Button>(window, "LinearReadRetry").IsFocused, "the line's Retry never got focus");
        down(false);

        await PressThenLeave(window, "LinearReadRetry", () => !shell.Linear.ShowsReadProblem);
    });

    [Fact]
    public Task A_Retry_that_a_newer_read_overtakes_still_ends_on_the_first_row() => OnUi(async () =>
    {
        var (window, shell, down) = await OpenPaged();
        down(true);
        Press(window, "LinearShowMore");
        await Until(window, () => Named<Button>(window, "LinearReadRetry").IsFocused, "the line's Retry never got focus");
        down(false);
        var older = Server.LinearIssuesGate = new TaskCompletionSource();
        Press(window, "LinearReadRetry");
        var retry = shell.Linear.Reading;
        var newer = Server.LinearIssuesGate = new TaskCompletionSource();
        var refresh = shell.Linear.RetryStrip();
        Server.LinearIssuesGate = null;
        older.SetResult();
        await retry;
        Settle(window);

        newer.SetResult();
        await refresh;

        await Until(window, () => !shell.Linear.ShowsReadProblem && Named<Button>(window, "LinearRowTitle").IsFocused, "focus was dropped after an overtaken Retry");
    });

    [Fact]
    public Task The_lines_Retry_says_the_reason_to_a_screen_reader() => OnUi(async () =>
    {
        var (window, shell, down) = await OpenPaged();
        down(true);

        Press(window, "LinearShowMore");

        await Until(window, () => shell.Linear.ShowsReadProblem, "no line");
        Assert.Equal(shell.Linear.ReadProblemText, AutomationProperties.GetHelpText(Named<Button>(window, "LinearReadRetry")), StringComparer.Ordinal);
    });

    [Fact]
    public Task A_read_in_the_background_that_takes_the_focused_Retry_away_moves_the_focus_to_the_first_row() => OnUi(async () =>
    {
        var (window, shell, down) = await OpenPaged();
        down(true);
        Press(window, "LinearShowMore");
        await Until(window, () => Named<Button>(window, "LinearReadRetry").IsFocused, "the line's Retry never got focus");
        down(false);

        await shell.Linear.RetryStrip();

        await Until(window, () => !shell.Linear.ShowsReadProblem && Named<Button>(window, "LinearRowTitle").IsFocused, "the focus was lost with the Retry");
    });

    [Fact]
    public Task A_failed_Retry_does_not_make_a_later_read_jump_to_the_first_row() => OnUi(async () =>
    {
        var (window, shell, down) = await OpenPaged();
        down(true);
        Press(window, "LinearShowMore");
        await Until(window, () => Named<Button>(window, "LinearReadRetry").IsFocused, "the line's Retry never got focus");
        Press(window, "LinearReadRetry");
        await shell.Linear.Reading;
        Settle(window);
        IInputElement? nowhere = null;
        _ = window.FocusManager!.Focus(nowhere); // why: a shown window has a focus manager
        down(false);

        await shell.Linear.RetryStrip();
        Settle(window);

        Assert.False(shell.Linear.ShowsReadProblem);
        Assert.False(Named<Button>(window, "LinearRowTitle").IsFocused, "a later read took the focus");
    });

    [Fact]
    public Task A_choices_Retry_that_works_moves_the_focus_to_the_first_row() => OnUi(async () =>
    {
        var (window, shell, _) = await OpenWithFocusOnChoicesRetry();
        Server.LinearLookupsFor = null;

        Press(window, "LinearChoicesRetry");

        await Until(window, () => !shell.Linear.ShowsChoicesFailed && Named<Button>(window, "LinearRowTitle").IsFocused, "focus was dropped after the choices Retry");
    });

    [Fact]
    public Task A_failed_list_read_that_hides_the_focused_choices_Retry_moves_the_focus_to_its_own_Retry() => OnUi(async () =>
    {
        var (window, shell, down) = await OpenWithFocusOnChoicesRetry();
        down(true);

        await shell.Linear.RetryStrip();

        await Until(window, () => shell.Linear.ShowsReadProblem && Named<Button>(window, "LinearReadRetry").IsFocused, "the focus was lost with the choices Retry");
    });
}
