using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Home;
using Aw.Sindri.Ui.Views.Controls.Rows;
using Aw.Sindri.Ui.Views.Home;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>Home as rows under the headless platform (home spec §7.1, §7.3, U1): the five tabs with their counts, the rows of the selected tab, and an empty tab's one line.</summary>
[Lane(TestLane.Integration)]
public sealed class HomeRowsPageTests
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

    private (HomeRowsPage Page, HomeRowsViewModel Home) Show(string scenario)
    {
        var home = new HomeRowsViewModel();
        home.Show(AwJson.Deserialize<HomeView>(Encoding.UTF8.GetBytes(GoldenFiles.Api("home", scenario)), SindriApiClient.Json).Value, _now);
        var page = new HomeRowsPage { DataContext = home };
        var window = new Window { Width = 1200, Height = 800, Content = page };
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

    private static List<ToggleButton> Tabs(HomeRowsPage page) => [.. page.GetVisualDescendants().OfType<ToggleButton>()];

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

    private static T Named<T>(HomeRowsPage page, string name)
        where T : Control => page.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private (HomeRowsPage Page, HomeRowsViewModel Home) ShowEmpty()
    {
        var home = new HomeRowsViewModel();
        var page = new HomeRowsPage { DataContext = home };
        var window = new Window { Width = 1200, Height = 800, Content = page };
        _windows.Add(window);
        window.Show();
        Settle(window);
        return (page, home);
    }

    [Fact]
    public Task The_row_list_and_the_tab_strip_are_one_Tab_stop_each() => OnUi(() =>
    {
        var (page, _) = Show("fixture");

        Assert.Equal(KeyboardNavigationMode.Once, KeyboardNavigation.GetTabNavigation(Named<RowList>(page, "HomeRowList")));
        Assert.Equal(KeyboardNavigationMode.Once, KeyboardNavigation.GetTabNavigation(Named<ItemsControl>(page, "HomeTabs")));
    });

    [Fact]
    public Task The_lists_Peek_Back_Open_and_Actions_requests_reach_the_page_model() => OnUi(() =>
    {
        var (page, home) = Show("fixture");
        var list = Named<RowList>(page, "HomeRowList");
        var row = home.Groups[0].Rows[1];
        var seen = new List<string>();
        home.OpenRequested += (_, e) => seen.Add("open " + e.Row.Key);
        home.ActionsRequested += (_, e) => seen.Add("actions " + e.Row.Key);

        list.RaisePeek(new RowRequestEventArgs { Item = row });
        Settle(_windows[0]);
        Assert.Equal(row.Key, home.Peeked?.Key);
        var pane = page.GetVisualDescendants().OfType<PeekPane>().Single();
        Assert.True(pane.IsVisible);
        Assert.Equal(row.Title, pane.Title);

        list.RaiseOpen(new RowRequestEventArgs { Item = row });
        list.RaiseActions(new RowRequestEventArgs { Item = row });
        list.RaiseBack(new RowRequestEventArgs { Item = row });
        Settle(_windows[0]);

        Assert.Equal(["open " + row.Key, "actions " + row.Key], seen, StringComparer.Ordinal);
        Assert.False(home.IsPeeking);
        Assert.False(pane.IsVisible);
    });

    [Fact]
    public Task Before_the_first_read_the_page_says_it_is_loading_and_not_that_a_tab_is_empty() => OnUi(() =>
    {
        var (page, _) = ShowEmpty();

        Assert.True(Named<TextBlock>(page, "HomeLoading").IsVisible);
        Assert.False(Named<StackPanel>(page, "HomeFailed").IsVisible);
        Assert.False(Named<TextBlock>(page, "HomeEmptyLine").IsVisible);
    });

    [Fact]
    public Task A_failed_read_shows_the_failed_line_with_Retry_and_Retry_asks_for_another_read() => OnUi(() =>
    {
        var (page, home) = ShowEmpty();
        var retries = 0;
        home.RetryRequested += (_, _) => retries++;

        home.MarkFailed();
        Settle(_windows[0]);

        Assert.False(Named<TextBlock>(page, "HomeLoading").IsVisible);
        Assert.True(Named<StackPanel>(page, "HomeFailed").IsVisible);
        Assert.Equal("Couldn't read Home", Named<TextBlock>(page, "HomeFailedLine").Text);
        Named<Button>(page, "HomeRetry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, retries);
    });

    [Fact]
    public Task A_degraded_page_shows_the_stale_banner() => OnUi(() =>
    {
        var (page, home) = ShowEmpty();
        var degraded = AwJson.Deserialize<HomeView>(Encoding.UTF8.GetBytes(GoldenFiles.Api("home", "fixture")), SindriApiClient.Json).Value
            with
            {
                Degraded = [new HomeDegradedView("source-stale", "GitHub last read 12 min ago")],
            };

        home.Show(degraded, _now);
        Settle(_windows[0]);

        var banner = Named<TextBlock>(page, "HomeStale");
        Assert.True(banner.IsVisible);
        Assert.Equal("GitHub last read 12 min ago", banner.Text);
    });

    [Fact]
    public Task The_Snoozed_button_in_the_header_toggles_the_snoozed_rows() => OnUi(() =>
    {
        var (page, home) = Show("snoozed");
        var button = Named<Button>(page, "HomeSnoozedToggle");
        Assert.Equal("Snoozed (1)", Assert.IsType<string>(button.Content));
        Assert.Equal(0, Named<RowList>(page, "HomeRowList").RealizedRowCount);

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(_windows[0]);

        Assert.True(home.ShowSnoozed);
        Assert.Equal(1, Named<RowList>(page, "HomeRowList").RealizedRowCount);
    });
}
