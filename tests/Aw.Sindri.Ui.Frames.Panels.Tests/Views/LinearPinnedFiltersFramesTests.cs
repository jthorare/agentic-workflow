using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Frames.Panels.Tests.Views;

/// <summary>
/// Work > Linear in the window (#5256): the filter row sits directly under the Sindri / Linear tabs and stays there while the updates and the issues scroll,
/// with no updates and with 320; it wraps in a narrow window; Tab reaches it before the updates; the updates card folds on its own; and an issue opened and
/// closed leaves the picks, the scroll position and the fold as they were. The Sindri view still scrolls with the page.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class LinearPinnedFiltersFramesTests : FrameHost
{
    private const double PanelGap = 16;

    private async Task<(Ui.Views.Shell.ShellWindow Window, ViewModels.Shell.ShellViewModel Shell)> OnLinear(string since, double width, double height = 700)
    {
        Server.LinearSinceAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, since);
        var (window, shell) = await Connected(width: width, height: height);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => Visible(window, "LinearStrip") && !shell.Linear.IsLoading, "the Linear view never showed");
        return (window, shell);
    }

    // N issues newly assigned: one group of N rows, five shown until Show all.
    private static string Updates(int count)
    {
        var items = new JsonArray();
        for (var i = 1; i <= count; i++)
        {
            var n = i.ToString(CultureInfo.InvariantCulture);
            items.Add(new JsonObject { ["kind"] = "assigned", ["key"] = "ENG-" + n, ["title"] = "Issue " + n, ["actor"] = null, ["at"] = "2025-12-31T23:00:00Z", ["from"] = null, ["to"] = null });
        }

        return new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = count, ["items"] = items }.ToJsonString();
    }

    private static string NoUpdates => GoldenFiles.Api("linear-since", "empty");

    private static double Top(Visual control, Visual within) => control.TranslatePoint(default, within)!.Value.Y;

    private static double Right(Visual control, Visual within) => control.TranslatePoint(new Point(control.Bounds.Width, 0), within)!.Value.X;

    private static List<ComboBox> Filters(Window window) => [.. Named<Grid>(window, "LinearFilterBar").GetVisualDescendants().OfType<ComboBox>()];

    private static void ShowAll(Window window)
    {
        Named<Button>(window, "LinearSinceGroupToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
    }

    private static async Task Pick(Window window, LinearWorkViewModel work, string team)
    {
        work.Filter("team").Pick(team);
        await work.Reading;
        Settle(window);
        Assert.Equal(team, work.Filter("team").Value);
    }

    private static void Click(Window window, Control control)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(at, MouseButton.Left, RawInputModifiers.None);
        Settle(window);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(320)]
    public Task The_filter_row_sits_directly_under_the_tabs_and_above_the_updates(int updates) => OnUi(async () =>
    {
        var (window, _) = await OnLinear(updates == 0 ? NoUpdates : Updates(updates), width: 1280);

        var tabs = Named<StackPanel>(window, "WorkSwitch");
        var bar = Named<Grid>(window, "LinearFilterBar");
        var card = Named<Border>(window, "LinearStrip");
        var under = Top(bar, window) - (Top(tabs, window) + tabs.Bounds.Height);
        Assert.InRange(under, 0, PanelGap + 2);   // the page's gap and the tabs' hairline, nothing else
        Assert.True(Top(card, window) >= Top(bar, window) + bar.Bounds.Height, "the updates come after the filters");
        Assert.Equal(updates == 0, Visible(window, "LinearSinceNothing"));
        Assert.All(Filters(window), f => Assert.True(f.IsEffectivelyVisible));
        Frame(window, updates == 0 ? "linear-filters-no-updates-1280" : "linear-filters-320-updates-1280", "l5256-");
    });

    [Fact]
    public Task With_320_updates_shown_the_filter_row_stays_put_while_the_updates_and_the_issues_scroll() => OnUi(async () =>
    {
        var (window, shell) = await OnLinear(Updates(320), width: 1280);
        ShowAll(window);

        var bar = Named<Grid>(window, "LinearFilterBar");
        var scroll = Named<ScrollViewer>(window, "LinearScroll");
        var pages = Named<ScrollViewer>(window, "Pages");
        Assert.Equal(320, window.GetVisualDescendants().OfType<Border>().Count(b => b.Name == "LinearSinceRowFrame"));
        var updates = Named<Button>(window, "LinearSinceRowOpen").FindAncestorOfType<ScrollViewer>() ?? throw new InvalidOperationException("No updates viewport");
        Assert.NotSame(scroll, updates);
        Assert.True(updates.Extent.Height > updates.Viewport.Height * 2, "the expanded group spans multiple viewports");
        var rest = Top(bar, window);

        updates.Offset = new Vector(0, updates.Extent.Height - updates.Viewport.Height);
        Settle(window);
        Assert.True(updates.Offset.Y > updates.Viewport.Height, "the updates scrolled");
        Assert.Equal(rest, Top(bar, window));
        Assert.Equal(0d, scroll.Offset.Y);

        scroll.Offset = new Vector(0, scroll.Extent.Height - scroll.Viewport.Height);   // past the updates card to the last issue
        Settle(window);

        Assert.True(scroll.Offset.Y > 0, "the issues scrolled");
        Assert.Equal(rest, Top(bar, window));
        Assert.Equal(0d, pages.Offset.Y);
        Assert.True(pages.Extent.Height <= pages.Viewport.Height + 0.5, "the page's own scroller has nothing to scroll on the Linear view");
        foreach (var filter in Filters(window))
        {
            Assert.True(filter.IsEffectivelyVisible, "a filter shows");
            Assert.InRange(Top(filter, window), 0, window.ClientSize.Height - filter.Bounds.Height);
        }

        await Pick(window, shell.Linear, "ENG");   // a filter changes from there, with no scroll back
        Assert.True(Visible(window, "LinearClearFilters"));
        Assert.Equal(rest, Top(bar, window));
        Frame(window, "linear-filters-320-updates-scrolled-1280", "l5256-");
    });

    [Fact]
    public Task The_Sindri_view_still_scrolls_with_the_page() => OnUi(async () =>
    {
        var (window, shell) = await OnLinear(Updates(320), width: 1280);
        var pages = Named<ScrollViewer>(window, "Pages");
        Assert.True(shell.IsFixedPage);
        Assert.Equal(ScrollBarVisibility.Disabled, pages.VerticalScrollBarVisibility);

        shell.Linear.Choose(linear: false);
        Settle(window);

        Assert.False(shell.IsFixedPage);
        Assert.NotEqual(ScrollBarVisibility.Disabled, pages.VerticalScrollBarVisibility);
        Assert.True(Visible(window, "SindriWork"));
        Assert.False(Visible(window, "LinearFilterBar"));

        shell.GoTo(PageId.Home);
        shell.Linear.Choose(linear: true);   // the Linear pick alone, on another page, pins nothing
        Settle(window);
        Assert.False(shell.IsFixedPage);
    });

    [Fact]
    public Task In_a_narrow_row_the_filters_wrap_and_a_picked_value_and_Clear_filters_stay_whole() => OnUi(async () =>
    {
        var (window, shell) = await OnLinear(Updates(320), width: 1000);
        await Pick(window, shell.Linear, "ENG");

        var bar = Named<Grid>(window, "LinearFilterBar");
        var filters = Filters(window);
        Assert.Equal(shell.Linear.Filters.Count + 1, filters.Count);
        // The window can't go below 1000; if the wrapping filters still fit on one line, narrow the row until they wrap.
        var clear = Named<Button>(window, "LinearClearFilters");
        if (!filters.Skip(1).Select(f => Math.Round(Top(f, bar), MidpointRounding.AwayFromZero)).Distinct().Skip(1).Any())
        {
            bar.Width = bar.Bounds.Width - (clear.TranslatePoint(default, bar)!.Value.X - Right(filters[^1], bar)) - filters[^1].Bounds.Width;
            Settle(window);
        }
        foreach (var filter in filters)
        {
            Assert.True(filter.IsEffectivelyVisible, "every filter is reachable");
            Assert.True(filter.TranslatePoint(default, bar)!.Value.X >= 0 && Right(filter, bar) <= bar.Bounds.Width + 0.5, "a filter never runs past the row");
            Assert.True(filter.Bounds.Width >= filter.DesiredSize.Width - 0.5, "a filter is as wide as its picked value needs");
        }

        Assert.Same(shell.Linear.Scope.Selected, filters[0].SelectedItem);
        Assert.Same(shell.Linear.Filter("team").Selected, filters[1].SelectedItem);
        Assert.True(filters.Skip(1).Select(f => Math.Round(Top(f, bar), MidpointRounding.AwayFromZero)).Distinct().Skip(1).Any(), "the filters wrap onto a second line");
        Assert.True(clear.IsEffectivelyVisible && clear.Bounds.Width >= clear.DesiredSize.Width - clear.Margin.Left - clear.Margin.Right - 0.5, "Clear filters shows whole");   // DesiredSize counts the margin, Bounds doesn't
        Assert.True(Right(clear, bar) <= bar.Bounds.Width + 0.5 && Right(clear, window) <= window.ClientSize.Width, "Clear filters is inside the row and the window");
        Assert.All(filters, f => Assert.True(Right(f, bar) <= clear.TranslatePoint(default, bar)!.Value.X + 0.5, "no filter runs under Clear filters"));
        Assert.True(Top(Named<Border>(window, "LinearStrip"), window) >= Top(bar, window) + bar.Bounds.Height, "the wrapped row pushes the updates down, never over them");
        Frame(window, "linear-filters-narrow-1000", "l5256-");
    });

    [Fact]
    public Task Tab_goes_from_the_tabs_through_every_filter_and_Clear_filters_before_the_updates() => OnUi(async () =>
    {
        var (window, shell) = await OnLinear(Updates(320), width: 1280);
        await Pick(window, shell.Linear, "ENG");
        Assert.True(Named<ToggleButton>(window, "WorkTabLinear").Focus(NavigationMethod.Tab));
        Settle(window);

        string[] expected = ["LinearScopeFilter", .. shell.Linear.Filters.Select(f => "filter:" + f.Key), "LinearClearFilters", "LinearStripToggle", "LinearStripMarkAllSeen"];
        var stops = new List<string>();
        for (var i = 0; i < expected.Length; i++)
        {
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, keySymbol: null);
            Settle(window);
            stops.Add(window.FocusManager?.GetFocusedElement() switch
            {
                ComboBox { DataContext: LinearFilterViewModel filter } => "filter:" + filter.Key,
                Control control => control.Name ?? control.GetType().Name,
                _ => "nothing",
            });
        }

        Assert.Equal(expected, stops, StringComparer.Ordinal);
    });

    [Fact]
    public Task A_request_for_the_filters_puts_focus_on_the_first_filter() => OnUi(async () =>
    {
        var (window, shell) = await OnLinear(Updates(320), width: 1280);

        shell.Linear.FocusFilters();
        await Until(window, () => window.FocusManager?.GetFocusedElement() is ComboBox, "focus never reached a filter");

        Assert.Same(Filters(window)[0], window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task The_updates_card_folds_to_its_header_with_the_count_and_Mark_all_seen_and_opens_again() => OnUi(async () =>
    {
        var (window, shell) = await OnLinear(Updates(320), width: 1280);
        var card = Named<Border>(window, "LinearStrip");
        var toggle = Named<ToggleButton>(window, "LinearStripToggle");
        var open = card.Bounds.Height;
        var issues = Top(Named<Border>(window, "LinearPanel"), window);
        Assert.Equal((true, true), (toggle.IsChecked == true, Visible(window, "LinearStripGroups")));

        Click(window, toggle);

        Assert.Equal((true, false), (shell.Linear.IsStripCollapsed, toggle.IsChecked == true));
        Assert.False(Visible(window, "LinearStripGroups"));
        Assert.True(Visible(window, "LinearStripMarkAllSeen"), "Mark all seen stays reachable");
        Assert.Equal("Since you last looked, 320 items", Named<TextBlock>(window, "LinearStripHeading").Text);
        Assert.True(card.Bounds.Height < open, "the folded card is shorter");
        Assert.True(Top(Named<Border>(window, "LinearPanel"), window) < issues, "the issues move up");
        Assert.True(Visible(window, "LinearGroups"), "the issue list is not folded with it");
        Frame(window, "linear-updates-folded-1280", "l5256-");

        Click(window, toggle);

        Assert.Equal((false, true), (shell.Linear.IsStripCollapsed, toggle.IsChecked == true));
        Assert.True(Visible(window, "LinearStripGroups"));
        Assert.Equal(open, card.Bounds.Height);
    });

    [Fact]
    public Task With_no_updates_the_card_has_no_fold_button() => OnUi(async () =>
    {
        var (window, _) = await OnLinear(NoUpdates, width: 1280);

        Assert.True(Visible(window, "LinearSinceNothing"));
        Assert.False(Visible(window, "LinearStripToggle"));
    });

    [Fact]
    public Task A_folded_card_still_shows_why_the_feed_fails_and_its_Reconnect() => OnUi(async () =>
    {
        var mine = JsonNode.Parse(GoldenFiles.Api("linear-issues", "mine"))!.AsObject();   // why: the golden is a JSON object
        mine["feed"] = new JsonObject { ["state"] = "failing", ["lastSyncedAt"] = "2025-12-31T22:05:00.0000000Z", ["code"] = "SND-CONTEXT-071", ["reread"] = null };
        Server.LinearIssuesAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, mine.ToJsonString());
        var (window, shell) = await OnLinear(Updates(320), width: 1280);

        await shell.Linear.ToggleStrip();
        Settle(window);

        Assert.False(Visible(window, "LinearStripGroups"));
        Assert.True(Visible(window, "LinearStripReason"));
        Assert.True(Visible(window, "LinearStripReconnect"));
        Assert.True(Top(Named<Border>(window, "LinearStrip"), window) >= Top(Named<Grid>(window, "LinearFilterBar"), window) + Named<Grid>(window, "LinearFilterBar").Bounds.Height, "the filters stay above the error");
        Frame(window, "linear-filters-error-folded-1280", "l5256-");
    });

    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task Opening_and_closing_an_issue_keeps_the_picks_the_scroll_position_and_the_open_card(double width) => OnUi(async () =>
    {
        var (window, shell) = await OnLinear(Updates(320), width);
        ShowAll(window);
        await Pick(window, shell.Linear, "ENG");
        var scroll = Named<ScrollViewer>(window, "LinearScroll");
        var team = Filters(window)[1];
        var picked = team.SelectedItem;
        scroll.Offset = new Vector(0, 400);
        Settle(window);
        var row = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "LinearSinceRowOpen" && Top(b, scroll) >= 0 && Top(b, scroll) + b.Bounds.Height <= scroll.Viewport.Height);
        Assert.True(row.Focus());
        Settle(window);
        var at = scroll.Offset.Y;
        Assert.True(at > 0, "the view is scrolled");

        row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.IsSheetShown, "the issue never opened");
        shell.CloseSheet();
        await Until(window, () => !shell.IsSheetShown, "the issue never closed");

        Assert.InRange(scroll.Offset.Y, at - 0.5, at + 0.5);
        Assert.Equal(("ENG", false), (shell.Linear.Filter("team").Value, shell.Linear.IsStripCollapsed));
        Assert.Same(picked, team.SelectedItem);
        Assert.True(Visible(window, "LinearStripGroups"));
    });

    [Fact]
    public Task Opening_and_closing_an_issue_keeps_a_folded_card_folded() => OnUi(async () =>
    {
        var (window, shell) = await OnLinear(Updates(320), width: 1280);
        await Pick(window, shell.Linear, "ENG");
        Click(window, Named<ToggleButton>(window, "LinearStripToggle"));
        Assert.True(shell.Linear.IsStripCollapsed);

        var title = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "LinearRowTitle" && b.IsEffectivelyVisible);
        title.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.IsSheetShown, "the issue never opened");
        shell.CloseSheet();
        await Until(window, () => !shell.IsSheetShown, "the issue never closed");

        Assert.Equal(("ENG", true), (shell.Linear.Filter("team").Value, shell.Linear.IsStripCollapsed));
        Assert.False(Visible(window, "LinearStripGroups"));
        Assert.True(Visible(window, "LinearStripMarkAllSeen"));
    });
}
