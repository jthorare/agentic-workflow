using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The rail's keys in the whole window, where the shell moves a focus that was lost to its page (issue 6774).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardRailShellTests : FrameHost
{
    private const string Ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";
    private const string Screen = """{"t":"frame","seq":1,"rows":["> "],"cursor":{"x":2,"y":0},"w":60,"h":1,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""";

    /// <summary>The ways a person starts or resumes an agent.</summary>
    public enum Way
    {
        Rail,
        RailByKey,
        ColumnClosed,
        ColumnOpen,
        UnderTheScreen,
        EmptyTerminal,
    }

    private static readonly string[] _comingUp = ["starting", "idle"];

    private static BoardCardView Card => BoardSamples.Card("crd_1", "To Do", "Plan the route");

    private static BoardCardView Running => BoardSamples.Card("crd_1", "In Progress", "Plan the route", sessions: 1);

    // a source that isn't connected yet: the read that says it is moves the shell's focus
    private static BoardSourceView NotConnected => BoardSamples.Github with { Usable = false };

    private readonly FakeTerminalConnector _connector = new() { Script = [Ready, Screen], StaysOpen = true };
    private readonly TaskCompletionSource<Result<CardWakeResult>> _answer = new();

    [Fact]
    public Task The_letters_typed_here_are_app_shortcuts_on_the_page() => OnRail(Card, open: false, static async (window, shell) =>
    {
        Type(window, PhysicalKey.C, "c");
        await Until(window, () => shell.Create.IsOpen);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_first_keys_after_a_click_on_Add_card_go_into_its_field(bool terminalHasKeys) => OnRail(Running, open: terminalHasKeys, async (window, shell) =>
    {
        if (terminalHasKeys)
        {
            await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached);
            _ = Panel(window).ChatTerminal.Focus(NavigationMethod.Tab);
            Settle(window);
            Assert.True(Panel(window).ChatTerminal.IsKeyboardFocusWithin);
        }

        Click(window, window.GetVisualDescendants().OfType<Button>().First(static b => b.Classes.Contains("board-add-card") && b.IsEffectivelyVisible));
        Settle(window);
        Type(window, PhysicalKey.C, "c");
        Type(window, PhysicalKey.A, "a");
        Type(window, PhysicalKey.B, "b");

        Assert.False(shell.Create.IsOpen);
        Assert.Equal("cab", Assert.Single(shell.Board.Columns, static c => c.IsAddingCard).NewCardTitle);
        Assert.DoesNotContain(_connector.Sent, static m => m.Contains("\"c\"", StringComparison.Ordinal));
    });

    // issue 6105: the menu bar's Add card has no button press, so the field takes the keys by itself
    [Fact]
    public Task The_first_keys_after_the_menu_bar_Add_card_go_into_its_field() => OnRail(Running, open: false, async (window, shell) =>
    {
        shell.Navigate(DeepLink.BoardAddCard);
        await Until(window, () => window.FocusManager?.GetFocusedElement() is TextBox { Name: "BoardAddCardBox" });
        Type(window, PhysicalKey.C, "c");
        Type(window, PhysicalKey.A, "a");
        Type(window, PhysicalKey.B, "b");

        Assert.Equal("cab", Assert.Single(shell.Board.Columns, static c => c.IsAddingCard).NewCardTitle);
    });

    // why: the page takes the focus as it is landed on, after the box is laid out
    [Fact]
    public Task The_menu_bar_Add_card_from_Home_keeps_the_keys_in_its_field() => OnRail(Running, open: false, async (window, shell) =>
    {
        shell.Navigate(DeepLink.HomeNeedsYou);
        Settle(window);
        PickAddCard(window, shell);
        Type(window, PhysicalKey.C, "c");

        Assert.False(shell.Create.IsOpen);
        Assert.Equal("c", Assert.Single(shell.Board.Columns, static c => c.IsAddingCard).NewCardTitle);
    });

    // why: the app lays out (at Render) before the jobs posted at Loaded and below run, and Settle alone would run those first
    private static void PickAddCard(Window window, ShellViewModel shell)
    {
        shell.Navigate(DeepLink.BoardAddCard);
        window.UpdateLayout();
        Settle(window);
        Settle(window);
    }

    private static bool? PageEnabled(Window window) => window.GetVisualDescendants().OfType<Border>().Single(static b => string.Equals(b.Name, "Page", StringComparison.Ordinal)).IsEnabled;

    [Fact]
    public Task The_menu_bar_Add_card_takes_the_keys_beside_a_docked_sheet() => OnRail(Running, open: false, async (window, shell) =>
    {
        shell.Navigate(new DeepLink(DeepLinkKind.Item, "ITM-1"));
        Settle(window);
        Assert.Equal((true, true), (shell.IsSheetShown, PageEnabled(window)));

        PickAddCard(window, shell);
        Type(window, PhysicalKey.C, "c");

        Assert.False(shell.Create.IsOpen);
        Assert.Equal("c", Assert.Single(shell.Board.Columns, static c => c.IsAddingCard).NewCardTitle);
    });

    [Fact]
    public Task The_menu_bar_Add_card_takes_no_keys_behind_a_covering_sheet() => OnRail(Running, open: false, async (window, shell) =>
    {
        window.Width = 900;
        Settle(window);
        shell.Navigate(new DeepLink(DeepLinkKind.Item, "ITM-1"));
        Settle(window);
        Assert.Equal((true, false), (shell.IsSheetShown, PageEnabled(window)));

        PickAddCard(window, shell);

        Assert.False(window.FocusManager?.GetFocusedElement() is TextBox { Name: "BoardAddCardBox" });
        Assert.Null(shell.Board.AddKeysFor);
    });

    [Fact]
    public Task The_menu_bar_Add_card_takes_the_keys_with_the_Mate_drawer_open() => OnRail(Running, open: false, async (window, shell) =>
    {
        shell.Mate.Open();
        Settle(window);

        PickAddCard(window, shell);
        Type(window, PhysicalKey.C, "c");

        Assert.False(shell.Create.IsOpen);
        Assert.Equal("c", Assert.Single(shell.Board.Columns, static c => c.IsAddingCard).NewCardTitle);
    });

    [Fact]
    public Task The_menu_bar_Add_card_takes_no_keys_behind_an_open_dialog() => OnRail(Running, open: false, async (window, shell) =>
    {
        Type(window, PhysicalKey.C, "c");
        await Until(window, () => shell.Create.IsOpen);

        shell.Navigate(DeepLink.BoardAddCard);
        Settle(window);
        Settle(window);

        Assert.True(shell.Create.IsOpen);
        Assert.False(window.FocusManager?.GetFocusedElement() is TextBox { Name: "BoardAddCardBox" });
    });

    [Theory]
    [InlineData(PhysicalKey.Escape)]
    [InlineData(PhysicalKey.Enter)]
    public Task The_terminal_does_not_get_the_keys_back_when_the_add_field_closes(PhysicalKey key) => OnRail(Running, open: true, async (window, shell) =>
    {
        await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached);
        _ = Panel(window).ChatTerminal.Focus(NavigationMethod.Tab);
        Settle(window);
        Click(window, window.GetVisualDescendants().OfType<Button>().First(static b => b.Classes.Contains("board-add-card") && b.IsEffectivelyVisible));
        Settle(window);
        Type(window, PhysicalKey.C, "c");

        window.KeyPressQwerty(key, RawInputModifiers.None);
        await Until(window, () => shell.Board.Columns.All(static c => !c.IsAddingCard));
        Type(window, PhysicalKey.B, "b");

        Assert.False(Panel(window).ChatTerminal.IsKeyboardFocusWithin);
        Assert.DoesNotContain(_connector.Sent, static m => m.Contains("\"b\"", StringComparison.Ordinal));
    });

    [Theory]
    [InlineData(Way.Rail)]
    [InlineData(Way.RailByKey)]
    [InlineData(Way.ColumnClosed)]
    [InlineData(Way.ColumnOpen)]
    [InlineData(Way.UnderTheScreen)]
    [InlineData(Way.EmptyTerminal)]
    public Task Keys_typed_while_the_agent_starts_never_reach_the_app(Way way) =>
        OnRail(way == Way.UnderTheScreen ? Running : Card, open: way != Way.ColumnClosed, async (window, shell) =>
        {
            await Press(window, shell, way);

            Type(window, PhysicalKey.C, "c");
            Type(window, PhysicalKey.G, "g");
            Type(window, PhysicalKey.H, "h");
            Assert.False(shell.Create.IsOpen);
            Assert.True(shell.Board.IsBoard);
            var panel = Panel(window);
            Assert.True(panel.ChatTerminal.IsKeyboardFocusWithin);

            Answer("resumed");
            await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached);
            await Until(window, () => panel.ChatTerminal.IsKeyboardFocusWithin);
            // then the seat says starting again and idle, as it does while the agent comes up
            foreach (var state in _comingUp)
            {
                Server.CardReplies = Seated(state);
                await shell.Board.LoadReplies(Token);
                Settle(window);
            }

            Assert.True(panel.ChatTerminal.IsKeyboardFocusWithin);
            Type(window, PhysicalKey.Q, "q");
            await Until(window, () => _connector.Sent.Any(static m => m.Contains("\"q\"", StringComparison.Ordinal)));
            Assert.False(shell.Create.IsOpen);
        });

    [Fact]
    public Task A_person_who_moved_the_focus_during_a_slow_resume_keeps_it() => OnRail(Card, open: true, async (window, shell) =>
    {
        await Press(window, shell, Way.EmptyTerminal);
        window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
        Settle(window);
        Answer("resumed");

        await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached);
        await Task.Delay(50, Token);
        Settle(window);

        Assert.False(Panel(window).ChatTerminal.IsKeyboardFocusWithin);
    });

    [Fact]
    public Task The_border_says_typing_goes_to_the_agent_only_while_the_terminal_has_the_focus() => OnRail(Running, open: true, async (window, shell) =>
    {
        var panel = Panel(window);
        await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached);
        var frame = panel.ChatTerminal.GetVisualDescendants().OfType<Border>().First(static b => b.Classes.Contains("frame"));
        _ = panel.ChatTerminal.Focus(NavigationMethod.Tab);
        Settle(window);
        var focused = frame.BorderBrush;

        _ = window.GetVisualDescendants().OfType<Border>().First(static b => b.Focusable && b.DataContext is BoardCardViewModel).Focus(NavigationMethod.Tab);
        Settle(window);

        Assert.True(shell.Board.DetailTerminal.IsPaneAccented);
        Assert.NotEqual(focused, frame.BorderBrush);
    });

    // the real app lost the keys a few seconds after a resume in a reopened app; these are the changes the rail sees in that time
    [Fact]
    public Task The_terminal_keeps_the_keys_while_the_board_and_the_seat_change_under_it() => OnRail(Card, open: true, async (window, shell) =>
    {
        await Press(window, shell, Way.EmptyTerminal);
        Answer("resumed");
        var panel = Panel(window);
        await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached && panel.ChatTerminal.IsKeyboardFocusWithin);

        foreach (var card in new[] { Running, Card, Running })
        {
            Server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github));
            await shell.Board.Refresh(new Uri("http://127.0.0.1:7410/"), Token);
            Settle(window);
            Assert.True(panel.ChatTerminal.IsKeyboardFocusWithin);
        }

        // the seat names another session, so the rail opens its terminal again
        Server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = new CardAgentSeatView(Occupant: "mate", State: "working", Route: "wake", Session: "claude-code/snd-10") };
        await shell.Board.LoadReplies(Token);
        await Until(window, () => shell.Board.DetailTerminal.Target?.Key == "claude-code/snd-10" && shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached);
        Assert.True(panel.ChatTerminal.IsKeyboardFocusWithin);
    });

    [Theory]
    [InlineData(PhysicalKey.Tab, RawInputModifiers.None)]
    [InlineData(PhysicalKey.Tab, RawInputModifiers.Shift)]
    [InlineData(PhysicalKey.Escape, RawInputModifiers.None)]
    public Task Tab_and_Escape_leave_a_terminal_whose_agent_still_starts(PhysicalKey key, RawInputModifiers modifiers)
    {
        (_connector.Script, _connector.EndsWith, _connector.StaysOpen) = ([], null, true);   // the socket is open and says nothing yet
        return OnRail(Card, open: true, async (window, shell) =>
        {
            await Press(window, shell, Way.Rail);
            Answer("started");
            await Until(window, () => _connector.Connected.Count == 1 && shell.Board.DetailTerminal.IsPaneAccented);
            var panel = Panel(window);
            Assert.True(panel.ChatTerminal.IsKeyboardFocusWithin);

            window.KeyPressQwerty(key, modifiers);
            Settle(window);

            Assert.False(panel.ChatTerminal.IsKeyboardFocusWithin);
        });
    }

    [Theory]
    [InlineData(PhysicalKey.Space)]
    [InlineData(PhysicalKey.Enter)]
    public Task A_button_inside_a_terminal_that_is_not_attached_takes_Space_and_Enter(PhysicalKey key)
    {
        (_connector.Script, _connector.EndsWith, _connector.StaysOpen) = ([Ready], 4001, false);
        return OnRail(Running, open: true, async (window, shell) =>
        {
            await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.TakenOver);
            var button = Panel(window).ChatTerminal.GetVisualDescendants().OfType<Button>().First(static b => b.Classes.Contains("card-button") && b.IsEffectivelyVisible);
            _ = button.Focus(NavigationMethod.Tab);
            var dials = _connector.Connected.Count;

            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);

            await Until(window, () => _connector.Connected.Count > dials);
        });
    }

    [Theory]
    [InlineData(Way.ColumnClosed)]
    [InlineData(Way.ColumnOpen)]
    public Task A_refused_column_start_gives_the_keys_back_to_its_button(Way way) => OnRail(Card, open: way != Way.ColumnClosed, async (window, shell) =>
    {
        await Press(window, shell, way);
        _answer.SetResult(new Error("SND-WAKE-009", ErrorKind.Unavailable, "Claude Code is not signed in"));

        await Until(window, () => window.FocusManager?.GetFocusedElement() is Button b && b.Classes.Contains("board-qa-primary") && b.FindAncestorOfType<BoardCardDetailPanel>() is null);
    });

    [Fact]
    public Task A_refused_column_start_leaves_a_person_who_moved_on_alone() => OnRail(Card, open: true, async (window, shell) =>
    {
        await Press(window, shell, Way.ColumnOpen);
        window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
        Settle(window);
        var moved = window.FocusManager?.GetFocusedElement();
        _answer.SetResult(new Error("SND-WAKE-009", ErrorKind.Unavailable, "Claude Code is not signed in"));
        await Until(window, () => !shell.Board.SelectedCard!.IsStarting);
        await Task.Delay(50, Token);
        Settle(window);

        Assert.Same(moved, window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task A_refused_Enter_in_the_terminal_leaves_the_keys_there() => OnRail(Running, open: true, async (window, shell) =>
    {
        var panel = Panel(window);
        await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached);
        shell.Board.DetailTerminal.SessionEnded();
        Settle(window);
        _ = panel.ChatTerminal.Focus(NavigationMethod.Tab);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(window, () => Server.Woken.Count == 1);

        _answer.SetResult(new Error("SND-WAKE-009", ErrorKind.Unavailable, "Claude Code is not signed in"));
        await Until(window, () => !shell.Board.SelectedCard!.IsStarting);
        await Task.Delay(50, Token);
        Settle(window);

        Assert.True(panel.ChatTerminal.IsKeyboardFocusWithin);
    });

    // a banner's click: from another page, the card is opened and its terminal takes the keys
    [Fact]
    public Task A_card_link_opens_the_board_on_the_card_with_the_keys_in_its_terminal() => OnRail(Running, open: false, async (window, shell) =>
    {
        shell.GoTo(PageId.Home);
        Settle(window);

        Follow(shell, "card/brd_1/crd_1");
        await Until(window, () => shell.Board.IsBoard && shell.IsWork && shell.Board.SelectedCard?.Id == "crd_1");
        await Until(window, () => Panel(window).ChatTerminal.IsKeyboardFocusWithin);
    });

    // issue 6878: the same link, from the Needs you row of a card whose agent asks
    [Fact]
    public Task A_click_on_an_asking_agents_row_opens_the_card_with_the_keys_in_its_terminal() => OnRail(Running, open: false, async (window, shell) =>
    {
        shell.GoTo(PageId.Home);
        Settle(window);
        shell.ShowNeedsYou(NeedsYouMapper.Map(new NeedsYouList([new NeedsYouRowView("agent-asks:crd_1", "agent-asks", "agent · asked you a question", new SubjectRefView("card", "crd_1"), Item: null, "Print the delivery list",
            "The agent asked you a question.", Repo: null, "colour", Clock.GetUtcNow(), RecordedOnly: false, Notice: null, AnswerKind: null, PrimaryAction: null, [], "x",
            Chip: null, Open: new NeedsYouOpenView("card/brd_1/crd_1", "Answer in its terminal"))], Empty: null, new AsOfView(1, 1, Clock.GetUtcNow(), Rebuilding: false, Stalled: false)), new CommandList([]), new HomeCounts(0, 0, 0)));

        shell.OpenNeedsYouRow("agent-asks:crd_1");

        await Until(window, () => shell.Board.IsBoard && shell.IsWork && shell.Board.SelectedCard?.Id == "crd_1");
        await Until(window, () => Panel(window).ChatTerminal.IsKeyboardFocusWithin);
    });

    [Theory]
    [InlineData("card/brd_1/crd_9")]
    [InlineData("card/brd_9/crd_1")]
    public Task A_link_to_a_card_that_is_gone_says_so(string link) => OnRail(Card, open: false, async (window, shell) =>
    {
        shell.GoTo(PageId.Home);
        Settle(window);

        Follow(shell, link);

        await Until(window, () => shell.Toast.Text == "That card is no longer on a board.");
        Assert.Null(shell.Board.SelectedCard);
    });

    // the board drawn before the person left still holds the card
    [Fact]
    public Task A_link_to_a_card_removed_while_the_board_was_not_shown_says_so() => OnRail(Card, open: false, async (window, shell) =>
    {
        shell.GoTo(PageId.Home);
        Settle(window);
        Server.SeedBoards(BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github));

        Follow(shell, "card/brd_1/crd_1");

        await Until(window, () => shell.Toast.Text == "That card is no longer on a board.");
        Assert.Null(shell.Board.SelectedCard);
    });

    [Fact]
    public Task A_card_link_whose_read_failed_is_let_go_when_the_person_opens_another_page() => OnRail(Card, open: false, async (window, shell) =>
    {
        shell.GoTo(PageId.Home);
        Settle(window);
        Server.BoardsError = new Error("SND-API-001", ErrorKind.Unavailable, "not running");
        Follow(shell, "card/brd_1/crd_1");
        await shell.Board.CatchUp;
        Settle(window);

        shell.GoTo(PageId.Home);
        Server.BoardsError = null;
        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        await shell.Board.Refresh(new Uri("http://127.0.0.1:7410/"), Token);
        Settle(window);

        Assert.Null(shell.Board.SelectedCard);
    });

    // the app was closed: the link is followed before Sindri has answered anything
    [Fact]
    public Task A_card_link_followed_before_the_first_read_opens_the_card_when_it_arrives() => OnUi(async () =>
    {
        Terminal = _connector;
        ServeUp = false;
        Server.SeedBoards(BoardSamples.Board([Running], [], leftBehind: 0, BoardSamples.Github));
        Server.CardReplies = FakeSindriApi.NoAgentRead;
        var (window, shell) = await Connected(width: 1400, height: 900);

        Follow(shell, "card/brd_1/crd_1");
        Settle(window);
        Records.Write(A.Record());
        Clock.Advance(TimeSpan.FromSeconds(5));

        await Until(window, () => shell.Board.SelectedCard?.Id == "crd_1");
        await Until(window, () => Panel(window).ChatTerminal.IsKeyboardFocusWithin);
    });

    private static void Follow(ShellViewModel shell, string text)
    {
        Assert.True(DeepLink.TryParse(text, out var link), text);
        shell.Navigate(link);
    }

    // one way into a start: the press is made and Sindri has not answered; the board is read again meanwhile
    private async Task Press(Window window, ShellViewModel shell, Way way)
    {
        if (way == Way.UnderTheScreen)
        {
            await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached);
            shell.Board.DetailTerminal.SessionEnded();
            Settle(window);
            Click(window, Named<Button>(Panel(window), "DetailRailResume"));
        }
        else if (way is Way.ColumnClosed or Way.ColumnOpen)
        {
            // the open rail covers part of the columns, so the press is made on the button itself, with the focus a click gives it
            var start = window.GetVisualDescendants().OfType<Button>().First(static b => b.Classes.Contains("board-qa-primary") && b.IsEffectivelyVisible && b.FindAncestorOfType<BoardCardDetailPanel>() is null);
            _ = start.Focus(NavigationMethod.Pointer);
            start.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }
        else if (way == Way.RailByKey)
        {
            _ = Named<Button>(Panel(window), "DetailRailButton").Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        }
        else
        {
            Click(window, Named<Button>(Panel(window), "DetailRailButton"));
        }

        await Until(window, () => Server.Woken.Count == 1);
        Server.SeedBoards(BoardSamples.Board([way == Way.UnderTheScreen ? Running : Card], [], leftBehind: 0, BoardSamples.Github));
        await shell.Board.Refresh(new Uri("http://127.0.0.1:7410/"), Token);
        Settle(window);
    }

    private void Answer(string outcome)
    {
        Server.CardReplies = Seated("starting");
        _answer.SetResult(new CardWakeResult(Server.Woken[0].RequestId, outcome, Session: "claude-code/snd-9"));
    }

    private static CardReplyDetailView Seated(string state) =>
        FakeSindriApi.NoAgentRead with { Agent = new CardAgentSeatView(Occupant: "mate", State: state, Route: "wake", Session: "claude-code/snd-9") };

    private static void Click(Window window, Button button)
    {
        var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
    }

    private static void Type(Window window, PhysicalKey key, string text)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyTextInput(text);
        Settle(window);
    }

    private static BoardCardDetailPanel Panel(Window window) => window.GetVisualDescendants().OfType<BoardCardDetailPanel>().First(static p => p.IsEffectivelyVisible);

    private Task OnRail(BoardCardView card, bool open, Func<Window, ShellViewModel, Task> body) => OnUi(async () =>
    {
        Terminal = _connector;
        Server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, NotConnected));
        Server.CardReplies = FakeSindriApi.NoAgentRead;
        Server.Wake = _ => _answer.Task;
        var (window, shell) = await Connected(width: 1400, height: 900);
        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        Settle(window);
        // as a person opens it: the keys are on the card in its column
        _ = window.GetVisualDescendants().OfType<Border>().First(static b => b.Focusable && b.DataContext is BoardCardViewModel).Focus(NavigationMethod.Pointer);
        Settle(window);
        if (open)
        {
            shell.Board.SelectCard(shell.Board.Columns.SelectMany(static c => c.Cards).Single());
            await shell.Board.LoadReplies(Token);
            await Until(window, () => window.GetVisualDescendants().OfType<BoardCardDetailPanel>().Any(static p => p.IsEffectivelyVisible));
        }

        await body(window, shell);
    });
}
