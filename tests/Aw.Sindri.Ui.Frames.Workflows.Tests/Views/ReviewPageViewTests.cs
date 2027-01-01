using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Icons;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>The review page in the window (review page spec §6.2 "Layout by width", §6.3; mockups review-a-1440, review-a-1000): the two layouts, the strip and Enter on a list row.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ReviewPageViewTests : FrameHost
{
    private async Task<(ShellWindow Window, ShellViewModel Shell)> OnPage(double width)
    {
        var (window, shell) = await Connected(width: width, height: 900);
        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await Until(window, () => shell.IsReviewPageShown && shell.ReviewPage.State == ReviewPageState.Ready && Visible(window, "ReviewPanelColumn"), "the review page never showed");
        return (window, shell);
    }

    // While Reload reads again the strip has no parts yet, so this can't throw the way Named would.
    private static bool FirstStripPartFocused(Visual within) =>
        within.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "ReviewStripSegment")?.IsFocused == true;

    private static Point Origin(Control control, Visual within) => control.TranslatePoint(default, within) ?? throw new InvalidOperationException(control.Name);

    [Fact]
    public Task At_1440_the_panel_column_is_420_wide_beside_the_diff() => OnUi(async () =>
    {
        var (window, shell) = await OnPage(1440);

        var column = Named<Control>(window, "ReviewPanelColumn");
        var diff = Named<Control>(window, "ReviewDiffPane");
        Assert.True(shell.ReviewPage.IsWide);
        Assert.Equal(420, column.Bounds.Width, precision: 0);
        Assert.True(Origin(diff, window).X >= Origin(column, window).X + column.Bounds.Width);   // beside, not under
        Assert.InRange(Math.Abs(Origin(column, window).Y - Origin(diff, window).Y), 0, 40);   // the two columns start at about the same height
    });

    [Fact]
    public Task At_1000_the_panels_stack_above_the_diff_with_only_required_checks_open() => OnUi(async () =>
    {
        var (window, shell) = await OnPage(1000);

        var column = Named<Control>(window, "ReviewPanelColumn");
        var diff = Named<Control>(window, "ReviewDiffPane");
        Assert.False(shell.ReviewPage.IsWide);
        Assert.True(Origin(diff, window).Y >= Origin(column, window).Y + column.Bounds.Height);   // under the panels, in one scroll
        Assert.Equal(["requiredChecks"], shell.ReviewPage.Panels.Where(p => !p.IsCollapsed).Select(p => p.Id), StringComparer.Ordinal);
        Assert.Equal(1, window.GetVisualDescendants().OfType<Control>().Count(c => c.Name == "ReviewPanelBody" && c.IsEffectivelyVisible));
    });

    [Fact]
    public Task The_strip_draws_one_segment_per_served_part_and_a_press_opens_its_panel() => OnUi(async () =>
    {
        var (window, shell) = await OnPage(1000);
        var segments = window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "ReviewStripSegment" && b.IsEffectivelyVisible).ToList();
        Assert.Equal(4, segments.Count);

        segments[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // "1 risky file"

        await Until(window, () => !shell.ReviewPage.Panels.Single(p => string.Equals(p.Id, "risk", StringComparison.Ordinal)).IsCollapsed, "the risk panel never opened");
    });

    // #5105: a muted part ("No required checks", "No doc named") has no glyph, so it draws no icon and keeps no gap for one.
    [Fact]
    public Task A_muted_strip_part_has_no_icon_slot_and_its_text_starts_at_the_pills_padding() => OnUi(async () =>
    {
        Server.ReviewPageAnswer = RouteAnswer.Api("reviews-pr", "empty-panels");
        var (window, _) = await OnPage(1440);

        var muted = window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Name == "ReviewStripSegment" && b.IsEffectivelyVisible && b.DataContext is ReviewStripSegmentViewModel { IsMuted: true })
            .ToList();
        Assert.Equal(2, muted.Count);
        Assert.All(muted, segment =>
        {
            var icon = segment.GetVisualDescendants().OfType<StateIcon>().Single();
            var text = segment.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible);
            var content = (Control)text.GetVisualParent()!;
            Assert.False(icon.IsVisible, "a muted strip part still shows its blank icon slot");
            Assert.Equal(0, Origin(text, content).X, precision: 0);   // the text opens the pill's content, right at its padding
        });
    });

    [Fact]
    public Task The_moving_line_has_a_Reload_button_that_reads_again_and_focuses_the_first_strip_part() => OnUi(async () =>
    {
        Server.ReviewPageAnswer = RouteAnswer.Api("reviews-pr", "moving");
        var (window, shell) = await OnPage(1440);
        var reads = Server.ReviewPageReads.Count;

        Named<Button>(window, "ReviewReload").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        await Until(window, () => Server.ReviewPageReads.Count > reads && shell.ReviewPage.State == ReviewPageState.Ready && FirstStripPartFocused(window), "Reload never read again and focused the strip");
        Assert.Equal(new ReviewFocus(ReviewFocusRegion.StripFirst), shell.ReviewPage.Focus);
    });

    [Fact]
    public Task Enter_on_a_list_row_opens_that_PRs_review_page() => OnUi(async () =>
    {
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.GoTo(PageId.Reviews);
        await Until(window, () => !shell.Reviews.IsLoading, "the Reviews page never read the list");
        var row = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ReviewRowFrame" && b.IsEffectivelyVisible);
        _ = row.Focus(NavigationMethod.Tab);

        row.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = row });

        await Until(window, () => shell.IsReviewPageShown && shell.ReviewPage.State == ReviewPageState.Ready, "Enter never opened the review page");
        Assert.Equal("acme/api#2071", shell.ReviewPage.Ref);
    });

    // A person's press on a list row: the list hides, and the keys must reach the page, not the hidden row.
    private async Task<(ShellWindow Window, ShellViewModel Shell)> OpenFromList()
    {
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.GoTo(PageId.Reviews);
        await Until(window, () => !shell.Reviews.IsLoading, "the Reviews page never read the list");
        var row = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ReviewRowFrame" && b.IsEffectivelyVisible);
        _ = row.Focus(NavigationMethod.Tab);
        row.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = row });
        await Until(window, () => shell.IsReviewPageShown && shell.ReviewPage.State == ReviewPageState.Ready, "Enter never opened the review page");
        return (window, shell);
    }

    private static bool FocusIsOnPage(Window window) =>
        window.FocusManager?.GetFocusedElement() is Visual focused && focused.GetSelfAndVisualAncestors().Contains(Named<Control>(window, "ReviewPageLayer"));

    private static void PressKey(Window window, Key key, PhysicalKey physical, string? symbol = null)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, symbol);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task Opening_from_the_list_moves_the_focus_into_the_page() => OnUi(async () =>
    {
        var (window, _) = await OpenFromList();

        await Until(window, () => FocusIsOnPage(window), "the focus stayed on the list row that just got hidden");
    });

    [Fact]
    public Task The_next_key_opens_the_next_pull_request_of_the_list() => OnUi(async () =>
    {
        var (window, shell) = await OpenFromList();
        await Until(window, () => FocusIsOnPage(window), "the focus stayed on the list row that just got hidden");
        var trail = shell.ReviewPage.Trail.ToList();
        var next = trail[trail.IndexOf(shell.ReviewPage.Shown) + 1];

        PressKey(window, Key.OemCloseBrackets, PhysicalKey.BracketRight, "]");

        await Until(window, () => shell.ReviewPage.Shown == next && shell.ReviewPage.State == ReviewPageState.Ready, "] never opened the next pull request");
    });

    [Fact]
    public Task The_next_key_in_the_chat_input_does_nothing() => OnUi(async () =>
    {
        var (window, shell) = await OpenFromList();
        await Until(window, () => FocusIsOnPage(window), "the focus stayed on the list row that just got hidden");
        var before = shell.ReviewPage.Shown;
        _ = Named<TextBox>(window, "ReviewChatInput").Focus(NavigationMethod.Tab);

        PressKey(window, Key.OemCloseBrackets, PhysicalKey.BracketRight, "]");

        Assert.Equal(before, shell.ReviewPage.Shown);
    });

    [Fact]
    public Task Esc_on_the_page_read_last_puts_the_focus_back_on_its_list_row() => OnUi(async () =>
    {
        var (window, shell) = await OpenFromList();
        await Until(window, () => FocusIsOnPage(window), "the focus stayed on the list row that just got hidden");
        PressKey(window, Key.OemCloseBrackets, PhysicalKey.BracketRight, "]");
        await Until(window, () => shell.ReviewPage.State == ReviewPageState.Ready && FocusIsOnPage(window), "] did not open the next pull request");
        var (repo, number) = shell.ReviewPage.Shown;

        PressKey(window, Key.Escape, PhysicalKey.Escape);

        await Until(window, () => !shell.IsReviewPageShown, "Esc never closed the review page");
        await Until(
            window,
            () => window.FocusManager?.GetFocusedElement() is Border focused && focused.DataContext is ReviewRowViewModel row && string.Equals(row.Repo, repo, StringComparison.Ordinal) && row.Number == number && string.Equals(focused.Name, "ReviewRowFrame", StringComparison.Ordinal),
            "the focus did not go back to the list row read last");
    });
}
