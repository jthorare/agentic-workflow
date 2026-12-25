using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Home;
using Aw.Sindri.Ui.Views.Controls.Rows;
using Aw.Sindri.Ui.Views.Home;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>Home as rows states and empty-line placement under the headless platform (issue #4226): loading, failed read, refresh error, truncation, the empty line under its head and the focus of Try again.</summary>
[Lane(TestLane.Integration)]
public sealed class HomeRowsStatesPageTests
{
    private readonly List<Window> _windows = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnUi(Action body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(HomeRowsStatesPageTests).Assembly)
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

    private (HomeRowsPage Page, Window Window) Mount(HomeRowsViewModel home, double width = 1200)
    {
        var page = new HomeRowsPage { DataContext = home };
        var window = new Window { Width = width, Height = 800, Content = page };
        _windows.Add(window);
        window.Show();
        Settle(window);
        return (page, window);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(HomeRowsPage page, string name)
        where T : Control => page.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    [Fact]
    public Task Before_the_first_read_the_page_shows_the_loading_line_and_six_skeleton_rows() => OnUi(() =>
    {
        var home = new HomeRowsViewModel();
        var (page, _) = Mount(home);

        Assert.True(home.IsLoading);
        Assert.True(Named<StackPanel>(page, "HomeLoading").IsVisible);
        Assert.Equal("Reading Home…", Named<TextBlock>(page, "HomeLoadingLine").Text);
        Assert.Equal(6, page.GetVisualDescendants().OfType<Grid>().Count(g => g.Classes.Contains("home-skrow")));
        Assert.False(Named<StackPanel>(page, "HomeFailed").IsVisible);
        Assert.False(Named<RowList>(page, "HomeRowList").IsVisible);
    });

    [Fact]
    public Task When_the_first_read_fails_the_page_shows_the_failed_line_and_Try_again_fires_RetryRequested() => OnUi(() =>
    {
        var home = new HomeRowsViewModel();
        var retries = 0;
        home.RetryRequested += (_, _) => retries++;
        home.ReadFailed("Views behind");
        var (page, _) = Mount(home);

        Assert.False(Named<StackPanel>(page, "HomeLoading").IsVisible);
        Assert.True(Named<StackPanel>(page, "HomeFailed").IsVisible);
        Assert.Contains("Couldn't read Home", Named<TextBlock>(page, "HomeFailedText").Text, StringComparison.Ordinal);
        Assert.False(Named<RowList>(page, "HomeRowList").IsVisible);
        Assert.False(Named<TextBlock>(page, "HomeEmptyLine").IsVisible);

        Named<Button>(page, "HomeRetry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(1, retries);
    });

    [Fact]
    public Task When_a_refresh_fails_the_old_rows_stay_and_Try_again_shows_above_them() => OnUi(() =>
    {
        var home = new HomeRowsViewModel();
        var retries = 0;
        home.RetryRequested += (_, _) => retries++;
        home.Show([HomePages.Of(HomePages.Row("gh:a"))], HomePages.Now);
        home.ReadFailed("Views behind");
        var (page, _) = Mount(home);

        Assert.True(Named<RowList>(page, "HomeRowList").IsVisible);
        Assert.Equal(1, Named<RowList>(page, "HomeRowList").RealizedRowCount);
        Assert.False(Named<StackPanel>(page, "HomeFailed").IsVisible);
        Assert.True(Named<Grid>(page, "HomeRefreshFailed").IsVisible);
        Assert.Contains("Couldn't refresh Home", Named<TextBlock>(page, "HomeRefreshFailedText").Text, StringComparison.Ordinal);

        Named<Button>(page, "HomeRefreshRetry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(1, retries);
    });

    [Fact]
    public Task A_truncated_read_shows_the_truncation_line_over_the_list() => OnUi(() =>
    {
        var home = new HomeRowsViewModel();
        home.Show([HomePages.Of(HomePages.Row("gh:a"), HomePages.Row("gh:b"))], HomePages.Now, truncated: true);
        var (page, _) = Mount(home);

        Assert.True(Named<Grid>(page, "HomeTruncatedLine").IsVisible);
        Assert.Contains("2 rows", Named<TextBlock>(page, "HomeTruncatedText").Text, StringComparison.Ordinal);
    });

    [Fact]
    public Task Folding_the_empty_Needs_you_header_hides_the_empty_line_and_unfolding_shows_it_again() => OnUi(() =>
    {
        var home = new HomeRowsViewModel();
        home.Show([HomePages.Of()], HomePages.Now);
        var (page, window) = Mount(home);
        var line = Named<TextBlock>(page, "HomeEmptyLine");
        Assert.True(line.IsVisible);

        home.Groups[0].IsCollapsed = true;
        Settle(window);
        Assert.False(line.IsVisible);

        home.Groups[0].IsCollapsed = false;
        Settle(window);
        Assert.True(line.IsVisible);
    });

    [Fact]
    public Task The_empty_line_moves_below_a_taller_group_header() => OnUi(() =>
    {
        var home = new HomeRowsViewModel();
        home.Show([HomePages.Of()], HomePages.Now);
        var (page, window) = Mount(home);
        var line = Named<TextBlock>(page, "HomeEmptyLine");
        var before = line.TranslatePoint(default, page)!.Value.Y;

        window.Resources["Row.GroupHeader"] = 48d;
        Settle(window);
        Settle(window);   // why: the line is placed after a layout pass, so it arranges in the next one

        var head = Assert.Single(Named<RowList>(page, "HomeRowList").GetVisualDescendants().OfType<RowGroupHeader>(), h => h.IsVisible && h.Group is not null);
        var headEnd = head.TranslatePoint(new Point(0, head.Bounds.Height), page)!.Value.Y;
        var after = line.TranslatePoint(default, page)!.Value.Y;
        Assert.True(after >= headEnd - 0.5 && after > before + 2, string.Create(CultureInfo.InvariantCulture, $"empty line at {after} (was {before}), head ends at {headEnd}"));
    });

    [Theory]
    [InlineData("HomeRetry", false)]
    [InlineData("HomeRefreshRetry", true)]
    public Task A_read_that_succeeds_moves_focus_from_Try_again_to_the_list(string button, bool loaded) => OnUi(() =>
    {
        var home = new HomeRowsViewModel();
        if (loaded)
        {
            home.Show([HomePages.Of(HomePages.Row("gh:a"))], HomePages.Now);
        }

        home.ReadFailed("Views behind");
        var (page, window) = Mount(home);
        Assert.True(Named<Button>(page, button).Focus(NavigationMethod.Tab));

        home.Show([HomePages.Of(HomePages.Row("gh:a"))], HomePages.Now);
        Settle(window);

        Assert.True(Named<RowList>(page, "HomeRowList").IsKeyboardFocusWithin);
    });
}
