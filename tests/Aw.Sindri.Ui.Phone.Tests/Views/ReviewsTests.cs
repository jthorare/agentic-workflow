using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.Phone.Tests.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The Reviews tab on the screen: who scrolls, what is drawn, and what a fold or a dropped link leaves as it was.</summary>
[Trait("Lane", "integration")]
public sealed class ReviewsTests
{
    private const double Closed = 381;
    private const double Upright = 585;
    private const double Open = 866;

    [Fact]
    public void Reviews_slot_holds_the_page_and_not_the_placeholder()
    {
        var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make("shell-reviews"));
        Assert.IsNotType<PendingTab>(Assert.Single(home.Pages, static p => p.Id == PhoneTabId.Reviews).Model);
    }

    [Theory]
    [InlineData(Closed)]
    [InlineData(Upright)]
    [InlineData(Open)]
    public Task The_diff_is_its_pages_only_scroller_and_draws_only_what_is_in_view(double width) => OnUi(() =>
    {
        var (window, _, tab) = Show("R4-review-diff", width);
        Long(tab, 1500);
        Dispatcher.UIThread.RunJobs();
        var diff = Diff(window);
        Assert.Empty(diff.GetVisualAncestors().OfType<ScrollViewer>());
        Assert.InRange(Lines(diff), 1, 250);

        // The list guesses its height until it has drawn the rows, so the end is reached in steps, as with a finger.
        for (var i = 0; i < 200 && diff.List.ContainerFromIndex(Picked(tab).Diff.Rows.Count - 1) is null; i++)
        {
            diff.Scroll.Offset = new Vector(0, diff.Scroll.Offset.Y + diff.Scroll.Viewport.Height);
            Dispatcher.UIThread.RunJobs();
            Assert.InRange(Lines(diff), 1, 250);
        }

        Assert.NotNull(diff.List.ContainerFromIndex(Picked(tab).Diff.Rows.Count - 1));
        window.Close();
    });

    [Fact]
    public Task Wrap_turns_the_sideways_scroll_off_and_the_swipe_back_keeps_its_edge() => OnUi(() =>
    {
        var (window, _, tab) = Show("R4-review-diff", Closed);
        var side = Side(window);
        Assert.True(side.Extent.Width > side.Viewport.Width);
        Assert.True(side.TranslatePoint(default, window)!.Value.X >= 24);
        Picked(tab).Diff.ToggleWrap.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        side = Side(window);
        Assert.Equal(ScrollBarVisibility.Disabled, side.HorizontalScrollBarVisibility);
        Assert.True(side.Extent.Width <= side.Viewport.Width + 0.5);
        window.Close();
    });

    [Fact]
    public Task VoiceOver_hears_what_happened_to_a_line() => OnUi(() =>
    {
        var (window, _, _) = Show("R4-review-diff", Closed);
        var names = Diff(window).GetVisualDescendants().OfType<DiffLineText>().Select(static t => ControlAutomationPeer.CreatePeerForElement(t).GetName()).ToList();
        Assert.Contains(names, static n => n.StartsWith("line 10, removed: ", StringComparison.Ordinal));
        Assert.Contains(names, static n => n.StartsWith("line 10, added: ", StringComparison.Ordinal));
        window.Close();
    });

    [Fact]
    public Task A_tap_on_a_line_opens_the_sheet_on_that_line() => OnUi(() =>
    {
        var (window, _, tab) = Show("R4-review-diff", Closed);
        var line = Diff(window).GetVisualDescendants().OfType<DiffLineText>().First(static t => t.Text!.Contains("async Task Send", StringComparison.Ordinal));
        var at = line.TranslatePoint(new Point(10, line.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Line 10, added", Assert.IsType<ReviewFixSheetViewModel>(tab.Sheet).LineName);
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_fold_keeps_the_place_in_the_diff(bool wraps) => OnUi(() =>
    {
        var (window, _, tab) = Show("R4-review-diff", Closed);
        Long(tab, 600);
        if (wraps)
        {
            Picked(tab).Diff.ToggleWrap.Execute(parameter: null);
        }

        Dispatcher.UIThread.RunJobs();
        var diff = Diff(window);
        diff.Scroll.Offset = new Vector(0, 2500);
        Dispatcher.UIThread.RunJobs();
        var row = Top(diff);
        foreach (var width in new[] { Open, Upright, Open, Closed })
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            Assert.Same(diff, Diff(window));
            Assert.Same(row, Top(diff));
        }

        window.Close();
    });

    [Fact]
    public Task A_fold_and_a_dropped_link_keep_the_review_being_typed() => OnUi(() =>
    {
        var (window, home, _) = Show("R5-review-submit", Closed);
        var box = Box(window);
        Assert.True(box.Focus());
        box.Text = "typed on the closed phone";
        box.CaretIndex = 5;
        foreach (var width in new[] { Open, Upright, Open, Closed })
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(("typed on the closed phone", true, 5), (Box(window).Text, Box(window).IsFocused, Box(window).CaretIndex));
        }

        home.Follow(LinkState.Reconnecting(1));
        Dispatcher.UIThread.RunJobs();
        home.Follow(LinkState.Connected(7415));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("typed on the closed phone", Box(window).Text);
        window.Close();
    });

    [Fact]
    public Task The_sheet_keeps_the_focus_inside_and_gives_it_back_when_it_closes() => OnUi(() =>
    {
        var (window, _, tab) = Show("R5-review-submit", Closed);
        var host = window.GetVisualDescendants().OfType<ModalSheetHost>().Single(static h => h.IsVisible);
        for (var i = 0; i < 12; i++)
        {
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, keySymbol: null);
            Assert.True(host.IsKeyboardFocusWithin);
        }

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(host.IsVisible);
        Press(window, "Discard");
        Assert.False(host.IsVisible);
        Assert.Null(tab.Sheet);
        Assert.True(window.GetVisualDescendants().OfType<ReviewDetailView>().Single().ReviewButton.IsFocused);
        window.Close();
    });

    [Fact]
    public Task Back_gives_the_focus_to_the_row_that_was_opened() => OnUi(() =>
    {
        var (window, _, _) = Show("R1-reviews-queue", Closed);
        var row = window.GetVisualDescendants().OfType<Button>().First(static b => b.DataContext is PhoneReviewRow);
        Press(row);
        var back = window.GetVisualDescendants().OfType<ReviewDetailView>().Single().BackButton;
        Assert.True(back.IsFocused);
        Press(back);
        Assert.True(row.IsFocused);
        window.Close();
    });

    [Fact]
    public Task The_open_phone_gives_the_list_two_parts_of_five() => OnUi(() =>
    {
        var (window, _, _) = Show("R1-reviews-queue", Open);
        var view = window.GetVisualDescendants().OfType<ReviewsView>().Single();
        var detail = view.GetVisualDescendants().OfType<ReviewDetailView>().Single();
        Assert.Equal(1.5, detail.Bounds.Width / view.ListSide.Bounds.Width, precision: 1);
        Assert.False(detail.BackButton.IsVisible);
        window.Close();
    });

    private static void Long(ReviewsViewModel tab, int lines)
    {
        var patch = ReviewsRig.Lines(lines).Replace("\\n", "\n", StringComparison.Ordinal).Replace("line", "a long line of code that goes on well past the side of a closed phone", StringComparison.Ordinal);
        var file = new ReviewDiffFileView("src/long.cs", "modified", PreviousPath: null, Similarity: null, lines, 0, patch, Omitted: null, Note: null, "x");
        var diff = Picked(tab).Diff;
        diff.Show(new ReviewDiffView("ready", Text: null, 1, Capped: false, [new ReviewDiffGroupView("Core", Folded: false, [file])]), "long", []);
        while (diff.Rows.OfType<DiffMoreRow>().FirstOrDefault() is { } more)
        {
            more.Show.Execute(parameter: null);
        }
    }

    private static object Top(ReviewPatchView diff) => diff.List.GetRealizedContainers()
        .Where(c => c.TranslatePoint(new Point(0, c.Bounds.Height), diff.Scroll)!.Value.Y > 0).MinBy(static c => c.Bounds.Y)!.DataContext!;

    private static int Lines(ReviewPatchView diff) => diff.GetVisualDescendants().OfType<DiffLineText>().Count();

    private static ScrollViewer Side(Window window) => Diff(window).GetVisualDescendants().OfType<ScrollViewer>().First(static s => s.Classes.Contains("side"));

    private static ReviewPatchView Diff(Window window) => window.GetVisualDescendants().OfType<ReviewPatchView>().Single();

    private static PhoneReviewDetailViewModel Picked(ReviewsViewModel tab) => Assert.IsType<PhoneReviewDetailViewModel>(tab.Panes.Picked);

    private static (Window Window, HomeViewModel Home, ReviewsViewModel Tab) Show(string fixture, double width)
    {
        var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make(fixture));
        var view = new PhoneView();
        view.Slot.Content = home;
        var window = new Window { Width = width, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, home, home.Pages.Select(static p => p.Model).OfType<ReviewsViewModel>().Single());
    }

    private static TextBox Box(Window window) => window.GetVisualDescendants().OfType<TextBox>().Single(static b => string.Equals(b.Name, "BodyBox", StringComparison.Ordinal));

    private static void Press(Window window, string words) =>
        Press(window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, words, StringComparison.Ordinal)));

    private static void Press(Button button)
    {
        button.Command?.Execute(button.CommandParameter);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ReviewsTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
