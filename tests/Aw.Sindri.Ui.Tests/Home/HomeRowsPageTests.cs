using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Home;
using Aw.Sindri.Ui.Views.Controls.Rows;
using Aw.Sindri.Ui.Views.Home;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>Home as rows under the headless platform (home spec §7.1, §7.3, U1): the five tabs with their counts, the rows of the selected tab, and an empty tab's one line.</summary>
[Lane(TestLane.Integration)]
public sealed partial class HomeRowsPageTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 12, 9, 10, 0, TimeSpan.Zero);

    private readonly List<Window> _windows = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnUi(Action body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(HomeRowsPageTests).Assembly)
            .Dispatch(() =>
            {
                try
                {
                    body();
                }
                finally
                {
                    _windows.ForEach(w => w.Close());
                    Dispatcher.UIThread.RunJobs();
                }

                return true;
            }, Token);

    private (HomeRowsPage Page, HomeRowsViewModel Home) Show(string scenario) =>
        Show(AwJson.Deserialize<HomeView>(Encoding.UTF8.GetBytes(GoldenFiles.Api("home", scenario)), SindriApiClient.Json).Value with { Sources = null }, _now);

    private (HomeRowsPage Page, HomeRowsViewModel Home) Show(HomeView read, DateTimeOffset now, double width = 1200)
    {
        var home = new HomeRowsViewModel();
        home.Show([read], now);
        var page = new HomeRowsPage { DataContext = home };
        var window = new Window { Width = width, Height = 800, Content = page };
        _windows.Add(window);
        window.Show();
        Settle(window);
        return (page, home);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static List<ToggleButton> Tabs(HomeRowsPage page) => [.. page.GetVisualDescendants().OfType<ToggleButton>().Where(t => t.Classes.Contains("home-tab"))];

    // Two repos and two urgencies, so both filters are offered.
    private static HomeView Filterable(params string[] order) => HomePages.Of([.. order.Select(id => id == "a" ? HomePages.Decision(id, repo: "api", places: 2) : HomePages.Row(id, repo: "web"))]);

    private static T Named<T>(HomeRowsPage page, string name)
        where T : Control => page.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static List<ComboBox> Offered(HomeRowsPage page) => [.. page.GetVisualDescendants().OfType<ComboBox>().Where(c => c.IsEffectivelyVisible)];

    private Visual? Focused() => _windows[0].FocusManager?.GetFocusedElement() as Visual;

    private string? FocusedKey() => (Focused()?.FindAncestorOfType<Row>(includeSelf: true)?.DataContext as HomeRowItem)?.Key;

    private void Press(Key key, PhysicalKey physical)
    {
        _windows[0].KeyPress(key, RawInputModifiers.None, physical, keySymbol: null);
        Settle(_windows[0]);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task The_filter_bar_fits_its_drop_downs_the_count_and_Clear_filters(double width) => OnUi(() =>
    {
        var (page, home) = Show(Filterable("a", "b", "c"), HomePages.Now, width);
        Assert.Equal(["All repos, filter by repo", "Any urgency, filter by urgency"], Offered(page).Select(c => Avalonia.Automation.AutomationProperties.GetName(c)), StringComparer.Ordinal);   // no project is known, so none is offered
        Assert.False(Named<Button>(page, "HomeClearFilters").IsVisible);

        Offered(page)[0].SelectedItem = home.Filters[0].Choices.Single(c => c.Text == "web");
        Settle(_windows[0]);

        var clear = Named<Button>(page, "HomeClearFilters");
        Assert.Equal((true, "2 of 3 shown"), (clear.IsEffectivelyVisible, Named<TextBlock>(page, "HomeShownLine").Text));
        Assert.True(clear.TranslatePoint(new Point(clear.Bounds.Width, 0), page)!.Value.X <= width - 24, "Clear filters stays inside the page's inset");
        Assert.Equal(2, page.GetVisualDescendants().OfType<RowList>().Single().RealizedRowCount);
    });

    [Fact]
    public Task A_refresh_that_reorders_the_list_keeps_focus_on_the_same_row() => OnUi(() =>
    {
        var (page, home) = Show(Filterable("a", "b", "c"), HomePages.Now);
        home.FocusRows();
        Settle(_windows[0]);
        Assert.Equal("a", FocusedKey());

        home.Show([Filterable("c", "b", "d", "a")], HomePages.Now);
        Settle(_windows[0]);

        Assert.Equal("a", FocusedKey());
        Assert.Equal(4, page.GetVisualDescendants().OfType<RowList>().Single().RealizedRowCount);
    });

    [Fact]
    public Task Escape_on_a_row_clears_the_filters_and_stays_on_the_row() => OnUi(() =>
    {
        var (_, home) = Show(Filterable("a", "b", "c"), HomePages.Now);
        home.Filters[0].Pick("web");
        Settle(_windows[0]);
        home.FocusRows();
        Settle(_windows[0]);

        Press(Key.Escape, PhysicalKey.Escape);

        Assert.Equal((false, "b"), (home.IsFiltered, FocusedKey()));
    });

    [Fact]
    public Task A_filter_that_hides_the_focused_row_and_every_other_leaves_focus_in_the_list_so_Escape_clears_it() => OnUi(() =>
    {
        var (page, home) = Show(Filterable("a", "b"), HomePages.Now);
        home.FocusRows();
        Settle(_windows[0]);
        home.Filters[0].Pick("api");
        home.Filters[2].Pick("waiting");
        Settle(_windows[0]);
        Assert.Equal("No match: the filters hide 2 rows", Named<TextBlock>(page, "HomeEmptyLine").Text);

        Press(Key.Escape, PhysicalKey.Escape);

        Assert.Equal((false, null), (home.IsFiltered, home.EmptyLine));
    });

    [Fact]
    public Task Clear_filters_hands_its_focus_to_the_first_filter() => OnUi(() =>
    {
        var (page, home) = Show(Filterable("a", "b"), HomePages.Now);
        home.Filters[0].Pick("web");
        Settle(_windows[0]);
        var clear = Named<Button>(page, "HomeClearFilters");
        _ = clear.Focus(NavigationMethod.Tab);

        clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(_windows[0]);

        Assert.False(home.IsFiltered);
        Assert.Same(Offered(page)[0], Focused());
    });

    [Fact]
    public Task Clearing_a_focused_filter_that_hides_hands_focus_to_the_list() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a", repo: "api"), HomePages.Row("b", repo: "web")), HomePages.Now);
        home.Filters[0].Pick("api");
        home.Show([HomePages.Of(HomePages.Row("b", repo: "web"))], HomePages.Now);
        Settle(_windows[0]);
        var combo = Assert.Single(Offered(page));
        Assert.True(home.FocusFilters());
        Settle(_windows[0]);
        Assert.Same(combo, Focused());

        Assert.True(home.ClearFilters());
        Settle(_windows[0]);

        Assert.False(home.HasFilters);
        Assert.Same(Named<RowList>(page, "HomeRowList"), Focused());
    });

    [Fact]
    public Task A_refresh_that_hides_a_focused_filter_hands_focus_to_the_list() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a", repo: "api"), HomePages.Row("b", repo: "web")), HomePages.Now);
        Assert.True(home.FocusFilters());
        Settle(_windows[0]);
        Assert.Same(Offered(page)[0], Focused());

        home.Show([HomePages.Of(HomePages.Row("b", repo: "web"))], HomePages.Now);
        Settle(_windows[0]);

        Assert.False(home.HasFilters);
        Assert.Same(Named<RowList>(page, "HomeRowList"), Focused());
    });

    [Fact]
    public Task A_refresh_that_swaps_offered_filters_hands_focus_to_the_list_instead_of_an_invisible_combo() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a", repo: "api"), HomePages.Row("b", repo: "web")), HomePages.Now);
        Assert.True(home.FocusFilters());
        Settle(_windows[0]);
        Assert.Same(Offered(page)[0], Focused());

        home.Show([HomePages.Of(HomePages.Decision("a", repo: "web", project: "Alpha"), HomePages.Decision("b", repo: "web", project: "Beta"))], HomePages.Now);
        Settle(_windows[0]);

        Assert.Same(Named<RowList>(page, "HomeRowList"), Focused());
    });

    [Fact]
    public Task A_refresh_that_hides_an_unpicked_filter_keeps_focus_on_Clear_filters() => OnUi(() =>
    {
        var (page, home) = Show(Filterable("a", "b"), HomePages.Now);
        home.Filters[2].Pick("blocking");
        Settle(_windows[0]);
        var clear = Named<Button>(page, "HomeClearFilters");
        _ = clear.Focus(NavigationMethod.Tab);
        Settle(_windows[0]);
        Assert.Same(clear, Focused());

        home.Show([HomePages.Of(HomePages.Decision("a", repo: "web"), HomePages.Row("b", repo: "web"))], HomePages.Now);
        Settle(_windows[0]);

        Assert.True(home.IsFiltered);
        Assert.Same(clear, Focused());
    });

    [Fact]
    public Task The_source_line_shows_over_the_list_only_while_a_source_is_behind() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of() with { Sources = [new("workflow-questions", "unavailable", HomePages.Now.AddMinutes(-18))] }, HomePages.Now, width: 1000);
        var line = Named<Grid>(page, "HomeSourceLine");
        Assert.Equal((true, "Not up to date: workflow questions (last read 08:52)"), (line.IsVisible, Named<TextBlock>(page, "HomeSourceText").Text));
        Assert.Equal("Nothing waiting in what Sindri could read", Named<TextBlock>(page, "HomeEmptyLine").Text);

        home.Show([HomePages.Of()], HomePages.Now);
        Settle(_windows[0]);

        Assert.Equal((false, "Nothing needs you."), (line.IsVisible, Named<TextBlock>(page, "HomeEmptyLine").Text));
    });

    [Fact]
    public Task The_source_line_gives_each_reason_its_own_line_and_wraps_a_long_one() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of() with { Sources = [new("reviews", "unavailable", LastGoodRead: null, "no login"), new("home-lanes", "unavailable", LastGoodRead: null, "no answer")] }, HomePages.Now, width: 1000);
        var text = Named<TextBlock>(page, "HomeSourceText");
        Assert.Equal(("Not up to date:\nreviews: no login\nagent lanes: no answer", 3), (text.Text, text.TextLayout.TextLines.Count));

        home.Show([HomePages.Of() with { Sources = [new("reviews", "unavailable", LastGoodRead: null, string.Join(' ', Enumerable.Repeat("a long reason", 40)))] }], HomePages.Now);
        Settle(_windows[0]);

        Assert.True(text.TextLayout.TextLines.Count > 1);
        Assert.True(text.Bounds.Width <= 1000);
    });

    [Fact]
    public Task A_decision_row_draws_and_speaks_its_next_action() => OnUi(() =>
    {
        var (page, _) = Show(Filterable("a"), HomePages.Now);

        var row = page.GetVisualDescendants().OfType<Row>().Single(r => r.DataContext is HomeRowItem);
        Assert.Equal(("Answer the question", false), (row.Layout.Sub, row.Layout.TitleTrimmed));
        Assert.Contains("Answer the question, 2 places ask, repo api", Avalonia.Automation.AutomationProperties.GetName(row), StringComparison.Ordinal);
    });

    [Fact]
    public Task The_header_draws_the_five_tabs_with_their_counts_and_the_list_draws_the_rows() => OnUi(() =>
    {
        var (page, _) = Show("fixture");

        Assert.Equal(["All, 6", "Reviews, 3", "Messages, 1", "Work, 0", "Agents, 2"], Tabs(page).Select(t => Avalonia.Automation.AutomationProperties.GetName(t)), StringComparer.Ordinal);
        Assert.Equal([true, false, false, false, false], Tabs(page).Select(t => t.IsChecked == true));
        var list = page.GetVisualDescendants().OfType<RowList>().Single();
        Assert.True(list.IsVisible);
        Assert.Equal(6, list.RealizedRowCount);
        var title = page.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "HomeRowsTitle", StringComparison.Ordinal));
        Assert.Equal("Home", title.Text);
        Assert.True(title.Bounds.Right <= Tabs(page)[0].TranslatePoint(default, page)!.Value.X, "the title sits left of the tabs, in the one header row");
        Assert.Equal(15, title.FontSize);   // the frame's header title, not the 24 px page title
        Assert.All(Tabs(page), tab =>
        {
            Assert.Equal(24, tab.Bounds.Height, 0.5);   // the frame's pill
            var words = tab.GetVisualDescendants().OfType<TextBlock>().ToList();
            Assert.Equal(2, words.Count);
            var tops = words.ConvertAll(w => w.TranslatePoint(default, tab)!.Value.Y);
            Assert.Equal(tops[0], tops[1], 0.5);   // the word and its count sit on one line
            Assert.Equal(words[0].FontSize, words[1].FontSize);
            Assert.Equal((24 - words[0].Bounds.Height) / 2, tops[0], 0.5);   // centred in the pill
        });
        Assert.All(list.GetVisualDescendants().OfType<Row>().Where(r => r.IsVisible && r.DataContext is HomeRowItem), r => Assert.Empty(r.Layout.Chips));   // the why cell is plain text
        var titles = list.GetVisualDescendants().OfType<Row>().Where(r => r.IsVisible && r.DataContext is HomeRowItem { Id.Length: 0 }).Select(r => r.Layout.TitleRect.X).ToList();
        Assert.NotEmpty(titles);
        Assert.All(titles, x => Assert.Equal(52, x, 0.5));   // a row with no id starts its title on the text edge
    });

    [Fact]
    public Task A_click_on_a_tab_shows_its_rows_and_checks_it() => OnUi(() =>
    {
        var (page, home) = Show("fixture");

        Tabs(page)[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(_windows[0]);

        Assert.Equal(HomeSplit.Reviews, home.Split);
        Assert.Equal([false, true, false, false, false], Tabs(page).Select(t => t.IsChecked == true));
        Assert.Equal(3, page.GetVisualDescendants().OfType<RowList>().Single().RealizedRowCount);
    });

    [Fact]
    public Task A_tab_with_no_rows_shows_its_one_line_in_place_of_the_list() => OnUi(() =>
    {
        var (page, home) = Show("fixture");

        home.Select(HomeSplit.Work);
        Settle(_windows[0]);

        var line = page.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "HomeEmptyLine", StringComparison.Ordinal));
        Assert.Equal((true, "Nothing in Work"), (line.IsVisible, line.Text));
        var list = page.GetVisualDescendants().OfType<RowList>().Single();
        Assert.True(list.IsVisible);
        Assert.Equal(0, list.RealizedRowCount);
        var head = Assert.Single(list.GetVisualDescendants().OfType<RowGroupHeader>(), h => h.IsVisible && h.Group is not null);   // the Needs you head stays, with its 0
        Assert.Contains("0", head.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text), StringComparer.Ordinal);
        var at = line.TranslatePoint(default, page)!.Value;
        var headEnd = head.TranslatePoint(new Point(0, head.Bounds.Height), page)!.Value.Y;
        Assert.True(Math.Abs(at.X - 52) <= 0.5 && at.Y >= headEnd - 0.5, string.Create(CultureInfo.InvariantCulture, $"the line is at {at.X},{at.Y}; the head ends at {headEnd}"));
    });

    private static Aw.Sindri.Ui.Api.Home.HomeRowView Moving(string id) => HomePages.Row(id) with { Group = "moving", WaitsOn = "CI" };

    private static RowGroupHeader Head(HomeRowsPage page, string heading) =>
        page.GetVisualDescendants().OfType<RowGroupHeader>().Single(h => h.IsEffectivelyVisible && h.Group is HomeRowGroup g && string.Equals(g.Heading, heading, StringComparison.Ordinal));

    private void ExpandMoving(HomeRowsViewModel home)
    {
        home.MovingExpanded = true;
        Settle(_windows[0]);
    }

    private void Read(HomeRowsViewModel home, params Aw.Sindri.Ui.Api.Home.HomeRowView[] rows)
    {
        home.Show([HomePages.Of(rows)], HomePages.Now);
        Settle(_windows[0]);
    }

    [Fact]
    public Task Two_reads_keep_the_focused_tab_and_the_folded_group() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        home.Groups[1].IsCollapsed = true;
        var tab = Tabs(page)[1];
        _ = tab.Focus(NavigationMethod.Tab);
        Settle(_windows[0]);

        Read(home, HomePages.Row("a"), HomePages.Row("b"), Moving("m"));
        Read(home, HomePages.Row("b"), Moving("m"), Moving("n"));

        Assert.Same(tab, Focused());
        Assert.Equal("Reviews, 3", Avalonia.Automation.AutomationProperties.GetName(tab));
        Assert.True(home.Groups[1].IsCollapsed);
        Assert.Equal(1, page.GetVisualDescendants().OfType<RowList>().Single().RealizedRowCount);
    });

    [Fact]
    public Task A_read_that_reorders_the_list_never_focuses_the_cursor_row_again() => OnUi(() =>
    {
        var (_, home) = Show(Filterable("a", "b", "c"), HomePages.Now);
        home.FocusRows();
        Settle(_windows[0]);
        Press(Key.End, PhysicalKey.End);
        Assert.Equal("c", FocusedKey());
        var row = Assert.IsType<Row>(Focused());
        var again = 0;
        row.GotFocus += (_, _) => again++;

        home.Show([Filterable("c", "a", "b")], HomePages.Now);
        Settle(_windows[0]);

        Assert.Same(row, Focused());
        Assert.Equal(("c", 0), (FocusedKey(), again));
    });

    [Fact]
    public Task A_focused_head_whose_group_leaves_gives_focus_to_what_is_now_at_its_place() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        _ = Head(page, "Moving").Focus(NavigationMethod.Tab);
        Settle(_windows[0]);

        Read(home, HomePages.Row("a"));

        Assert.Equal("a", FocusedKey());
    });

    [Fact]
    public Task A_read_keeps_a_focused_head() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        var head = Head(page, "Moving");
        _ = head.Focus(NavigationMethod.Tab);
        Settle(_windows[0]);

        Read(home, HomePages.Row("a"), HomePages.Row("b"), Moving("m"));

        Assert.Same(head, Focused());
    });

    [Fact]
    public Task A_focused_row_that_moves_to_Needs_you_keeps_the_focus() => OnUi(() =>
    {
        var (_, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        ExpandMoving(home);
        home.FocusRows();
        Settle(_windows[0]);
        Press(Key.End, PhysicalKey.End);

        Read(home, HomePages.Row("a"), HomePages.Row("m"));

        Assert.Equal("m", FocusedKey());
    });

    [Fact]
    public Task A_focused_Minion_tab_that_leaves_gives_focus_to_All() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a")), HomePages.Now);
        home.Show([HomePages.Of(HomePages.Row("a"))], HomePages.Now, minion: [HomePages.Of(HomePages.Row("z") with { Channel = "minion" })]);
        Settle(_windows[0]);
        _ = Tabs(page)[^1].Focus(NavigationMethod.Tab);
        Settle(_windows[0]);

        Read(home, HomePages.Row("a"));

        Assert.Same(Tabs(page)[0], Focused());
    });

    [Fact]
    public Task The_first_row_key_skips_a_folded_group() => OnUi(() =>
    {
        var (_, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        ExpandMoving(home);
        home.Groups[0].IsCollapsed = true;
        Settle(_windows[0]);

        home.FocusRows();
        Settle(_windows[0]);

        Assert.Equal("m", FocusedKey());
    });

    [Fact]
    public Task A_read_keeps_the_scroll_place() => OnUi(() =>
    {
        Aw.Sindri.Ui.Api.Home.HomeRowView[] rows = [.. Enumerable.Range(0, 60).Select(static n => HomePages.Row("r" + n.ToString(CultureInfo.InvariantCulture)))];
        var (page, home) = Show(HomePages.Of(rows), HomePages.Now);
        var list = page.GetVisualDescendants().OfType<RowList>().Single();
        list.ScrollTo(400);
        Settle(_windows[0]);

        Read(home, rows);

        Assert.Equal(400, list.GetVisualDescendants().OfType<ScrollViewer>().First().Offset.Y, 0.5);
    });
}
