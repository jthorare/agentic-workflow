using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The list "Live agents" frames the agent of the card the panel shows, and no other (issue 6945).</summary>
[Lane(TestLane.Integration)]
public sealed class BoardLiveAgentsFrameTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static readonly BoardCardView _first = BoardSamples.Card("crd_1", "To Do", "Plan the route", sessions: 1);
    private static readonly BoardCardView _second = BoardSamples.Card("crd_2", "In Progress", "Fix the date picker", sessions: 1);
    private static readonly BoardCardView _third = BoardSamples.Card("crd_3", "In Progress", "Share a trip", BoardSamples.Pr(34, "Share a trip", ci: "fail"), sessions: 1);

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_click_frames_that_row_and_only_that_row_and_a_second_click_keeps_it() => OnBoard(async (window, hub) =>
    {
        foreach (var id in (string[])["crd_2", "crd_3", "crd_1", "crd_1"])
        {
            Click(window, id);

            Assert.Equal((id, id), (hub.SelectedCard?.Id, Framed(window)));
        }

        await Task.CompletedTask;
    }, _first, _second, _third);

    [Fact]
    public Task The_frame_stays_on_the_panels_card_when_the_list_changes_its_order() => OnBoard(async (window, hub) =>
    {
        Click(window, "crd_2");
        window.MouseMove(new Point(window.Width - 5, 5));

        await Reread(window, hub, _third, _second, _first);

        Assert.Equal("crd_3 crd_2 crd_1", string.Join(' ', Rows(window).Select(Id)));
        Assert.Equal("crd_2", Framed(window));
    }, _first, _second, _third);

    [Fact]
    public Task A_closed_panel_frames_no_row() => OnBoard((window, hub) =>
    {
        Click(window, "crd_2");
        window.MouseMove(new Point(window.Width - 5, 5));

        hub.CloseDetail();
        Settle(window);

        Assert.Equal(string.Empty, Framed(window));
        return Task.CompletedTask;
    }, _first, _second, _third);

    [Fact]
    public Task Of_two_cards_added_and_started_one_after_the_other_only_the_panels_row_is_framed() => OnBoard(async (window, hub) =>
    {
        List<BoardCardView> cards = [_first];
        foreach (var title in (string[])["Fix the gate", "Fix the door"])
        {
            hub.Columns[0].BeginAddCard();
            Settle(window);
            var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && ReferenceEquals(b.DataContext, hub.Columns[0]));
            box.Text = title;
            Settle(window);
            window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Add and start", StringComparison.Ordinal))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var tries = 0; tries < 100 && !string.Equals(hub.SelectedCard?.Title, title, StringComparison.Ordinal); tries++)
            {
                await Task.Delay(20, Token);
                Settle(window);
            }

            var id = hub.SelectedCard!.Id;
            cards.Add(BoardSamples.Card(id, "To Do", title, sessions: 1));
            await Reread(window, hub, [.. cards]);

            Assert.Equal((title, id), (hub.SelectedCard?.Title, Framed(window)));
        }
    }, _first);

    [Fact]
    public Task The_frame_stays_under_the_pointer_and_with_the_keyboard_focus() => OnBoard((window, hub) =>
    {
        Click(window, "crd_2");
        var row = Rows(window).Single(static r => string.Equals(Id(r), "crd_2", StringComparison.Ordinal));
        Assert.True(row.IsPointerOver);
        Assert.Equal("crd_2", Framed(window));

        window.MouseMove(new Point(window.Width - 5, 5));
        _ = row.Focus(NavigationMethod.Tab);
        Settle(window);

        Assert.Equal((true, "crd_2"), (row.IsFocused, Framed(window)));
        return Task.CompletedTask;
    }, _first, _second, _third);

    [Fact]
    public Task A_card_opened_from_the_board_frames_its_row() => OnBoard((window, hub) =>
    {
        hub.SelectCard(hub.Columns.SelectMany(static c => c.All).Single(static c => string.Equals(c.Id, "crd_2", StringComparison.Ordinal)));
        Settle(window);

        Assert.Equal("crd_2", Framed(window));
        return Task.CompletedTask;
    }, _first, _second, _third);

    [Fact]
    public Task The_dot_and_the_word_of_a_running_agent_have_the_running_colour() => OnBoard((window, hub) =>
    {
        Assert.True(window.TryFindResource("Brush.Status.Running.Fg", window.ActualThemeVariant, out var running));
        var colour = ((ISolidColorBrush)running!).Color;

        Assert.Equal((colour, false), (StateColour(window, "crd_2"), StateColour(window, "crd_4") == colour));
        return Task.CompletedTask;
    }, _first, _second, BoardSamples.Card("crd_4", "In Progress", "Sign in by email", sessions: 1, working: 0));

    [Theory]
    [InlineData("waiting", "Brush.Status.Waiting.Fg")]
    [InlineData("failed", "Brush.Status.Error.Fg")]
    public Task The_dot_and_the_word_of_an_agent_that_waits_or_failed_have_that_colour(string tone, string brush) => OnBoard(
        (window, hub) =>
        {
            Assert.Equal((tone, Resource(window, brush)), (tone, StateColour(window, "crd_2")));
            return Task.CompletedTask;
        },
        _first,
        _second with { Status = new CardStatusView("Word", tone, "Line", Since: null) });

    [Fact]
    public Task The_open_cards_row_has_the_blue_of_the_open_card_on_the_board() => OnBoard(
        (window, hub) =>
        {
            Click(window, "crd_2");
            window.MouseMove(new Point(window.Width - 5, 5));
            Settle(window);

            var card = window.GetVisualDescendants().OfType<Border>().Single(static b => b.Classes.Contains("board-card") && b.Classes.Contains("selected"));
            var row = Rows(window).Single(static r => string.Equals(Id(r), "crd_2", StringComparison.Ordinal));
            Assert.Equal((Color?)Resource(window, "Brush.PrimaryHover"), Border(row));
            Assert.Equal(((ISolidColorBrush)card.BorderBrush!).Color, Border(row));
            return Task.CompletedTask;
        },
        _first,
        _second);

    [Fact]
    public Task The_open_cards_row_stays_blue_while_the_pointer_is_on_it_and_presses_it() => OnBoard(
        (window, hub) =>
        {
            var blue = (Color?)Resource(window, "Brush.PrimaryHover");
            Button Row(string id) => Rows(window).Single(r => string.Equals(Id(r), id, StringComparison.Ordinal));
            Click(window, "crd_2");
            Assert.Equal((true, blue), (Row("crd_2").IsPointerOver, Border(Row("crd_2"))));

            window.MouseDown(Middle(window, Row("crd_2")), MouseButton.Left);
            Settle(window);
            Assert.Equal((true, blue), (Row("crd_2").IsPressed, Border(Row("crd_2"))));
            window.MouseUp(Middle(window, Row("crd_2")), MouseButton.Left);

            window.MouseMove(Middle(window, Row("crd_1")));
            Settle(window);
            Assert.True(Row("crd_1").IsPointerOver);
            Assert.NotEqual(blue, Border(Row("crd_1")));
            return Task.CompletedTask;
        },
        _first,
        _second);

    [Fact]
    public Task A_screen_reader_hears_which_row_is_open() => OnBoard((window, hub) =>
    {
        string Open() => string.Join(' ', Rows(window).Where(static r => AutomationProperties.GetName(r)!.EndsWith(", open", StringComparison.Ordinal)).Select(Id));
        Assert.Equal(string.Empty, Open());

        Click(window, "crd_2");
        Assert.Equal("crd_2", Open());

        Click(window, "crd_1");
        Assert.Equal("crd_1", Open());

        hub.CloseDetail();
        Settle(window);
        Assert.Equal(string.Empty, Open());
        return Task.CompletedTask;
    }, _first, _second);

    private static Color Resource(Window window, string key)
    {
        Assert.True(window.TryFindResource(key, window.ActualThemeVariant, out var found));
        return ((ISolidColorBrush)found!).Color;
    }

    private static Color StateColour(Window window, string id) =>
        ((ISolidColorBrush)Rows(window).Single(r => string.Equals(Id(r), id, StringComparison.Ordinal))
            .GetVisualDescendants().OfType<TextBlock>().Single(static t => t.Text!.StartsWith('●')).Foreground!).Color;

    private static string Id(Button row) => ((BoardAgentEntry)row.DataContext!).CardId;

    private static List<Button> Rows(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("board-agent-row"))];

    // a row is framed when its border is drawn in another colour than the quiet hairline every row has
    private static string Framed(Window window)
    {
        Assert.True(window.TryFindResource("Brush.Hairline", window.ActualThemeVariant, out var found));
        var quiet = ((ISolidColorBrush)found!).Color;
        return string.Join(' ', Rows(window).Where(row => Border(row) is { } color && color != quiet).Select(Id));
    }

    private static Color? Border(Button row) =>
        (row.GetVisualDescendants().OfType<ContentPresenter>().First().BorderBrush as ISolidColorBrush)?.Color;

    private static Point Middle(Window window, Button row) =>
        row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;

    // a real click: the pointer stays over the row, as a person's does
    private static void Click(Window window, string id)
    {
        var row = Rows(window).Single(r => string.Equals(Id(r), id, StringComparison.Ordinal));
        var at = Middle(window, row);
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

    private async Task Reread(Window window, BoardHubViewModel hub, params BoardCardView[] cards)
    {
        _server.SeedBoards(BoardSamples.Board(cards, [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        Settle(window);
    }

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, params BoardCardView[] cards) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardLiveAgentsFrameTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(BoardSamples.Board(cards, [], leftBehind: 0, BoardSamples.Github));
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
}
