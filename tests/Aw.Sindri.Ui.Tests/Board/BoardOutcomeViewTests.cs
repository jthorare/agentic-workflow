using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Theme;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The outcomes on the top line, on a finished board and in the card's details, used by pointer and keyboard.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardOutcomeViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly string[] _five = ["crd_1", "crd_2", "crd_3", "crd_4", "crd_5"];
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, double width, ComposedBoardView board, params string[] proven) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardOutcomeViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(board);
            _server.BoardOutcomes["brd_1"] = BoardOutcomeSamples.Board([.. proven.Select(static id => BoardOutcomeSamples.Proven(id, "Card " + id))]);
            _server.CardProof = BoardOutcomeSamples.Pack(BoardOutcomeSamples.Smaller);
            var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = width, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, hub);
            }
            finally
            {
                TextScale.Apply(Application.Current!.Resources, 1.0);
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

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static void Press(Window window, Key key)
    {
        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, keySymbol: null);
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, keySymbol: null);
        Settle(window);
    }

    [Theory]
    [InlineData(700, 1.0)]
    [InlineData(1000, 1.0)]
    [InlineData(1000, 1.3)]
    [InlineData(1440, 1.0)]
    [InlineData(1440, 1.3)]
    public Task The_line_keeps_who_waits_and_the_ratio_at_every_width(double width, double scale)
    {
        var board = BoardSamples.Board([.. _five.Select(static id => BoardSamples.Card(id, "Done", "Card " + id)), BoardTopLineSamples.Waiting("crd_w", "Export totals", 30)], [], leftBehind: 0, BoardSamples.Github);
        return OnBoard((window, hub) =>
        {
            TextScale.Apply(Application.Current!.Resources, scale);
            hub.SelectCard(hub.Columns.SelectMany(static c => c.All).First(static c => string.Equals(c.Id, "crd_w", StringComparison.Ordinal)));
            Settle(window);
            var strip = Named<Border>(window, "BoardStrip");

            foreach (var name in (string[])["BoardUrgentButton", "BoardOutcomesRatio", "BoardMenuButton"])
            {
                var part = Named<Button>(window, name);
                var left = part.TranslatePoint(default, strip)!.Value.X;
                Assert.True(part.IsEffectivelyVisible && left >= 0 && left + part.Bounds.Width <= strip.Bounds.Width + 0.5, $"{name} is on the line");
            }

            return Task.CompletedTask;
        }, width, board, _five);
    }

    [Fact]
    public Task A_wide_line_shows_three_chips_and_the_more_button_lists_the_rest() => OnBoard((window, hub) =>
    {
        var chips = window.GetVisualDescendants().OfType<Button>().Where(static b => b.Classes.Contains("board-outcome-chip") && b.DataContext is BoardOutcomeItem).ToList();
        Assert.Equal(3, chips.Count);
        Assert.All(chips, static c => Assert.True(c.IsEffectivelyVisible && c.Bounds.Width <= 180));
        Assert.Contains("65.8 KB", AutomationProperties.GetName(chips[0]), StringComparison.Ordinal);

        var more = Named<Button>(window, "BoardOutcomesMore");
        Assert.True(more.IsEffectivelyVisible);
        more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var items = window.GetVisualDescendants().OfType<MenuItem>().Concat(TopLevel.GetTopLevel(more)!.GetVisualDescendants().OfType<MenuItem>()).Distinct().ToList();
        Assert.Equal(2, items.Count);
        items[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Settle(window);

        Assert.Equal("crd_4", hub.SelectedCard?.Id);
        return Task.CompletedTask;
    }, width: 2200, BoardOutcomeSamples.Done(_five), _five);

    [Fact]
    public Task Enter_on_a_banner_row_opens_the_proof_and_Escape_gives_the_focus_back() => OnBoard((window, hub) =>
    {
        Assert.True(Named<Border>(window, "VerifiedOutcomesBanner").IsEffectivelyVisible);
        var row = window.GetVisualDescendants().OfType<Button>().First(static b => b.Classes.Contains("board-outcome-row"));
        Assert.True(row.Focus(NavigationMethod.Tab));

        Press(window, Key.Enter);

        Assert.Equal("crd_1", hub.SelectedCard?.Id);
        Assert.Equal("ProofRoot", (window.FocusManager?.GetFocusedElement() as Control)?.Name);

        Press(window, Key.Escape);

        Assert.Null(hub.SelectedCard);
        Assert.Same(row, window.FocusManager?.GetFocusedElement());
        return Task.CompletedTask;
    }, width: 1440, BoardOutcomeSamples.Done(_five), _five);

    [Fact]
    public Task A_long_list_of_outcomes_keeps_its_height_and_builds_only_what_shows()
    {
        string[] many = [.. Enumerable.Range(1, 200).Select(static i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"crd_{i}"))];
        return OnBoard((window, _) =>
        {
            Assert.True(Named<ScrollViewer>(window, "VerifiedOutcomesScroll").Bounds.Height <= 220);
            Assert.InRange(window.GetVisualDescendants().OfType<Button>().Count(static b => b.Classes.Contains("board-outcome-row")), 1, 40);
            return Task.CompletedTask;
        }, width: 1440, BoardOutcomeSamples.Done(many), many);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.3)]
    public Task Eight_outcomes_fit_the_details_and_a_pruned_one_keeps_its_numbers(double scale) => OnBoard(async (window, hub) =>
    {
        TextScale.Apply(Application.Current!.Resources, scale);
        _server.CardProof = BoardOutcomeSamples.Pack([.. Enumerable.Repeat(BoardOutcomeSamples.Smaller, 7), BoardOutcomeSamples.Smaller with { EvidenceRef = "shots/after.png" }]);
        await hub.FocusOutcomeCard("crd_1", Token);
        Settle(window);

        var cards = window.GetVisualDescendants().OfType<Border>().Where(static b => b.Classes.Contains("board-outcome-card")).ToList();
        Assert.Equal(8, cards.Count);
        foreach (var card in cards)
        {
            Assert.All(card.GetVisualDescendants().OfType<Control>().Where(static c => c.IsEffectivelyVisible), part =>
                Assert.True(part.TranslatePoint(new Point(part.Bounds.Width, 0), card)!.Value.X <= card.Bounds.Width + 0.5, "nothing leaves the card"));
        }

        var opens = window.GetVisualDescendants().OfType<Button>().Where(static b => b.Classes.Contains("board-outcome-open") && b.IsEffectivelyVisible).ToList();
        Assert.Equal(7, opens.Count);
        Assert.Contains(cards[7].GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, "Artifact pruned", StringComparison.Ordinal));
        Assert.Contains(cards[7].GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, "65.8 KB → 9.4 KB", StringComparison.Ordinal));

        opens[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Equal("This file isn't on this machine.", Named<SelectableTextBlock>(window, "ProofEvidenceFailed").Text);
    }, width: 1000, BoardOutcomeSamples.Done(_five), _five);
}
