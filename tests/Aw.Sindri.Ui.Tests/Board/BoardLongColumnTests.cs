using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A long column builds the cards near its viewport only, and every card is still reached by scrolling and by Tab (issues 2776 and 5997).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardLongColumnTests
{
    private const int Long = 60;

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Id(int i) => string.Create(CultureInfo.InvariantCulture, $"crd_{i}");

    private static ComposedBoardView Column(string lastTitle = "Card") => BoardSamples.Board(
        [.. Enumerable.Range(0, Long).Select(i => BoardSamples.Card(Id(i), "Backlog", i == Long - 1 ? lastTitle : "Card"))], [], leftBehind: 0, BoardSamples.Github);

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardLongColumnTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(Column());
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    // the cards built and in use; a recycled one that waits for its next card is hidden
    private static List<Border> Built(Window window) =>
        [.. window.GetVisualDescendants().OfType<Border>().Where(static b => b.Classes.Contains("board-card") && b.IsEffectivelyVisible)];

    private static Border? Built(Window window, string id) =>
        Built(window).Find(b => b.DataContext is BoardCardViewModel card && string.Equals(card.Id, id, StringComparison.Ordinal));

    private static ScrollViewer Scroll(Window window) =>
        Built(window)[0].FindAncestorOfType<ScrollViewer>() ?? throw new InvalidOperationException("the column has no ScrollViewer");

    [Fact]
    public Task Only_the_cards_near_the_viewport_are_built_and_scrolling_builds_the_last_one() => OnBoard((window, hub) =>
    {
        var built = Built(window).Count;
        for (var tries = 0; tries < 10 && Built(window, Id(Long - 1)) is null; tries++)
        {
            Scroll(window).ScrollToEnd();   // the length is an estimate until the cards near the end are built
            Settle(window);
        }

        Assert.InRange(built, 1, Long / 2);
        Assert.NotNull(Built(window, Id(Long - 1)));
        Assert.Equal(Long, hub.VisibleCards);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Tab_walks_past_the_cards_first_built() => OnBoard((window, _) =>
    {
        var first = Built(window).Count;
        Assert.True(Built(window, Id(0))!.Focus(NavigationMethod.Tab));
        Settle(window);

        var target = Id(first + 2);
        for (var presses = 0; presses < 1000 && !Focused(window, target); presses++)
        {
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Settle(window);
        }

        Assert.True(Focused(window, target));
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_re_read_keeps_the_scroll_position_and_the_focused_card() => OnBoard(async (window, hub) =>
    {
        var card = Built(window, Id(3))!;
        Assert.True(card.Focus(NavigationMethod.Tab));
        Settle(window);
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, 200);
        Settle(window);
        var offset = scroll.Offset;

        _server.SeedBoards(Column(lastTitle: "Changed"));
        await hub.Refresh(_url, Token);
        Settle(window);

        Assert.Equal(offset, scroll.Offset);
        Assert.Same(card, window.FocusManager?.GetFocusedElement());
        Assert.Equal(card.DataContext is BoardCardViewModel vm ? vm.Name : null, AutomationProperties.GetName(card));
    });

    [Fact]
    public Task The_focused_card_keeps_focus_when_the_column_scrolls_past_it() => OnBoard((window, _) =>
    {
        var card = Built(window, Id(0))!;
        Assert.True(card.Focus(NavigationMethod.Tab));
        Settle(window);

        Scroll(window).ScrollToEnd();
        Settle(window);

        Assert.Same(card, window.FocusManager?.GetFocusedElement());
        Assert.True(Focused(window, Id(0)));
        return Task.CompletedTask;
    });

    private static bool Focused(Window window, string id) =>
        window.FocusManager?.GetFocusedElement() is StyledElement { DataContext: BoardCardViewModel card } && string.Equals(card.Id, id, StringComparison.Ordinal);
}
