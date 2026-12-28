using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Home;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Controls.Rows;
using Aw.Sindri.Ui.Views.Home;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>Moving's head and the line past its cap under the headless platform (home spec §6.2; issue 7234).</summary>
public sealed partial class HomeRowsPageTests
{
    private static Aw.Sindri.Ui.Api.Home.HomeRowView[] ElevenMoving() => [.. "abcdefghijk".Select(static c => Moving(c.ToString()))];

    private (HomeRowsPage Page, ShellViewModel Shell) ShowCapped()
    {
        var shell = new ShellViewModel(new InMemoryEndpointRecords(), new FakeSindriApi(), new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        shell.HomeRows.Show([HomePages.Of(ElevenMoving())], HomePages.Now);
        shell.HomeRows.MovingExpanded = true;
        var page = new HomeRowsPage { DataContext = shell.HomeRows };
        var window = new Window { Width = 1200, Height = 800, Content = page };
        _windows.Add(window);
        window.Show();
        Settle(window);
        return (page, shell);
    }

    private static Row ShowAllLine(HomeRowsPage page) =>
        page.GetVisualDescendants().OfType<Row>().Single(r => r.IsVisible && r.DataContext is HomeRowItem item && string.Equals(item.Title, "Show all 11 in Agents", StringComparison.Ordinal));

    [Fact]
    public Task Enter_on_the_line_past_the_cap_opens_Agents() => OnUi(() =>
    {
        var (page, shell) = ShowCapped();
        _ = ShowAllLine(page).Focus(NavigationMethod.Tab);

        Press(Key.Enter, PhysicalKey.Enter);

        Assert.True(shell.IsAgents);
    });

    [Fact]
    public Task A_click_on_the_line_past_the_cap_opens_Agents() => OnUi(() =>
    {
        var (page, shell) = ShowCapped();
        var line = ShowAllLine(page);
        var at = line.TranslatePoint(new Point(line.Bounds.Width / 2, line.Bounds.Height / 2), _windows[0])!.Value;

        _windows[0].MouseDown(at, MouseButton.Left);
        _windows[0].MouseUp(at, MouseButton.Left);
        Settle(_windows[0]);

        Assert.True(shell.IsAgents);
    });

    [Fact]
    public Task A_screen_reader_hears_every_moving_line_in_the_head_count() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(ElevenMoving()), HomePages.Now);

        Assert.Equal("Moving: 11 CI runs, 11 rows, collapsed", AutomationProperties.GetName(Head(page, "Moving")));
        ExpandMoving(home);
        Assert.Equal("Moving, 11 rows, expanded", AutomationProperties.GetName(Head(page, "Moving")));
    });

    [Fact]
    public Task A_row_past_the_cap_leaves_once_the_focus_leaves_the_list() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(ElevenMoving()), HomePages.Now);
        ExpandMoving(home);
        home.FocusRows();
        for (var i = 0; i < 7; i++)
        {
            Press(Key.J, PhysicalKey.J);
        }

        Read(home, [Moving("A"), .. ElevenMoving()]);
        Assert.Equal(10, home.Groups[^1].Rows.Count);

        _ = Tabs(page)[0].Focus(NavigationMethod.Tab);
        Settle(_windows[0]);
        Read(home, [Moving("A"), .. ElevenMoving()]);

        Assert.Equal(9, home.Groups[^1].Rows.Count);
    });
}
