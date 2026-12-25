using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Headless view tests for collapsible Linear project groups in <see cref="BoardView"/> (issue 5253).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardProjectGroupsViewTests
{
    private const string KeyA = "linear:project/11111111-1111-4111-8111-111111111111";
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BoardView_toggles_project_groups_renders_collapsible_headers_stale_banner_and_opens_detail_panel()
    {
        var server = new FakeSindriApi();
        server.SeedBoards(SampleBoard());

        var ok = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardProjectGroupsViewTests).Assembly).Dispatch(async () =>
        {
            using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                AssertToggleAndFold(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
        Assert.True(ok);
    }

    private static void AssertToggleAndFold(Window window, BoardHubViewModel hub)
    {
        var menu = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "BoardMenuButton", StringComparison.Ordinal));
        var toggle = Assert.IsType<MenuFlyout>(menu.Flyout).Items.OfType<MenuItem>().Single(static i => string.Equals(i.Name, "BoardMenuByProject", StringComparison.Ordinal));
        var flat = window.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => string.Equals(s.Name, "BoardScroll", StringComparison.Ordinal));
        var grouped = window.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => string.Equals(s.Name, "BoardProjectGroupsScroll", StringComparison.Ordinal));
        Assert.Equal((true, false), (flat.IsEffectivelyVisible, grouped.IsEffectivelyVisible));

        toggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Settle(window);

        Assert.Equal((false, true), (flat.IsEffectivelyVisible, grouped.IsEffectivelyVisible));
        Assert.True(window.GetVisualDescendants().OfType<StackPanel>().Single(static p => string.Equals(p.Name, "BoardProjectStale", StringComparison.Ordinal)).IsEffectivelyVisible);

        var served = grouped.GetVisualDescendants().OfType<BoardCardLine>().Where(static l => l.IsEffectivelyVisible);
        Assert.Single(served);

        List<Button> headers = [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.Classes.Contains("board-project-head"))];
        Assert.Equal(2, headers.Count);
        headers[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.True(hub.ProjectGroups[0].IsCollapsed);
    }

    private static ComposedBoardView SampleBoard() => new(
        BoardSamples.Row,
        [BoardSamples.Card("crd_1", "In Progress", "Checkout API", issue: "ENG-1") with { Status = new CardStatusView("Running", "active", "Build · step 3 of 6", BoardSamples.Noon) }],
        [BoardSamples.PrOnly(BoardSamples.Pr(42, "Unlinked PR"))],
        LeftBehind: 0,
        BoardSamples.Github,
        ProjectGroups: new BoardProjectGroupingView(
            [
                new BoardProjectGroupView(KeyA, "Checkout", ["crd_1"], [], OpenCards: 1, DoneCards: 0, MergedPrs: 0, BlockedDecisions: 1, Url: "https://linear.app/acme/project/checkout"),
                new BoardProjectGroupView(Key: null, Name: null, [], ["acme/app#42"], OpenCards: 1, DoneCards: 0, MergedPrs: 0, BlockedDecisions: 0),
            ],
            Stale: true,
            StaleReason: "Linear project data is stale"));

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
