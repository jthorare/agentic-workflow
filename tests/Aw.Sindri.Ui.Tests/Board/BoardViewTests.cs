using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Aw.Sindri.Ui.Views.Terminal;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The board's view (PR 4 + Ph4b Clawban UI parity): focus ring, working card actions, sidebar and responsive collapse under 1200 px, detail panel, and inline Peek pane.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static readonly BoardCardView _withoutPr = BoardSamples.Card("crd_1", "In Progress", "Rate limit the export", sessions: 1, rexBlocks: ["blk_40"]);

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(BoardSamples.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, double width, params ComposedBoardView[] boards) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(boards);
            var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: _clock);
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
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private Task OnBoard(Func<Window, BoardHubViewModel, Task> body, params ComposedBoardView[] boards) => OnBoard(body, width: 1400, boards);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static Border Card(Window window, string id) =>
        window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("board-card") && b.DataContext is BoardCardViewModel card && string.Equals(card.Id, id, StringComparison.Ordinal));

    private static List<Button> Actions(Border card) => [.. card.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible)];

    private static Button Action(Border card, string name) => Actions(card).Single(b => string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));

    [Fact]
    public Task A_card_without_a_PR_shows_working_actions_and_hides_Open_PR() => OnBoard((window, _) =>
    {
        var card = Card(window, "crd_1");

        Assert.Equal(
            ["Move to In Review", Labels.BoardQuickActionMenuName, Labels.BoardOpenInRex, Labels.BoardPeekName, Labels.BoardMoveToName],
            Actions(card).Select(AutomationProperties.GetName),
            StringComparer.Ordinal);
        Assert.True(Action(card, "Move to In Review").IsEffectivelyEnabled);
        Assert.True(Action(card, Labels.BoardQuickActionMenuName).IsEffectivelyEnabled);
        Assert.True(Action(card, Labels.BoardOpenInRex).IsEffectivelyEnabled);
        Assert.True(Action(card, Labels.BoardPeekName).IsEffectivelyEnabled);
        return Task.CompletedTask;
    }, BoardSamples.Board([_withoutPr], [], leftBehind: 0, BoardSamples.Github));

    [Fact]
    public Task The_strip_button_reads_the_boards_repo() => OnBoard((window, _) =>
    {
        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "BoardConnect", StringComparison.Ordinal));

        Assert.Equal((true, "Read pull requests of acme/app"), (button.IsEffectivelyVisible, AutomationProperties.GetName(button)));
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal(["acme/app"], _server.ReadPullsRepos, StringComparer.Ordinal);
        return Task.CompletedTask;
    }, BoardSamples.Board([], [], leftBehind: 0, github: null) with { ReadPulls = "acme/app" });

    [Fact]
    public Task At_900px_a_refused_repo_is_said_in_full_under_the_boards_head() => OnBoard((window, _) =>
    {
        const string Fix = "Context is written in flow style or holds a single value, not a block map (fix: write context.sources.github as a block, or add the repo to it by hand)";
        _server.ReadPullsAnswer = RouteAnswer.Problem(System.Net.HttpStatusCode.BadRequest, "SND-PROFILE-001", Fix);
        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "BoardConnect", StringComparison.Ordinal));
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        var line = window.GetVisualDescendants().OfType<TextBlock>().Single(static t => string.Equals(t.Name, "BoardSource", StringComparison.Ordinal));
        var states = window.GetVisualDescendants().OfType<StackPanel>().Single(static p => string.Equals(p.Name, "BoardStates", StringComparison.Ordinal));
        Assert.Contains("by hand)", line.Text, StringComparison.Ordinal);
        Assert.InRange(line.TextLayout.WidthIncludingTrailingWhitespace, 1, line.Bounds.Width + 0.5);
        Assert.InRange(line.TextLayout.Height, 1, line.Bounds.Height + 0.5);
        var end = line.TranslatePoint(new Point(line.Bounds.Width, line.Bounds.Height), states)!.Value;
        Assert.InRange(end.X, 0, states.Bounds.Width);
        Assert.InRange(end.Y, 0, states.Bounds.Height);
        return Task.CompletedTask;
    }, width: 900, BoardSamples.Board([], [], leftBehind: 0, github: null) with { ReadPulls = "acme/app" });

    [Fact]
    public Task A_card_takes_keyboard_focus_and_draws_the_focus_ring_over_its_state_border() => OnBoard((window, _) =>
    {
        var card = Card(window, "acme/app#44");   // failing CI: the card has a red border at rest

        Assert.True(card.Focus(NavigationMethod.Tab));
        Settle(window);

        Assert.Equal(new Thickness(2), card.BorderThickness);
        Assert.Equal(Assert.IsType<ISolidColorBrush>(Application.Current!.FindResource("Brush.PrimaryHover"), exactMatch: false).Color, Assert.IsType<ISolidColorBrush>(card.BorderBrush, exactMatch: false).Color);
        return Task.CompletedTask;
    }, BoardSamples.Typical);

    [Fact]
    public Task Focus_stays_on_a_cards_button_while_another_card_changes() => OnBoard(async (window, hub) =>
    {
        var button = Action(Card(window, "acme/app#42"), Labels.BoardOpenInRex);
        Assert.True(button.Focus(NavigationMethod.Tab));

        _server.SeedBoards(BoardSamples.Typical with { Cards = [BoardSamples.Card("crd_1", "In Progress", "Rate limit the export", BoardSamples.Pr(40, ci: "pass"), sessions: 1), BoardSamples.Typical.Cards![1]] });
        await hub.Refresh(_url, Token);
        Settle(window);

        Assert.Same(button, window.FocusManager?.GetFocusedElement());
    }, BoardSamples.Typical);

    [Fact]
    public Task Under_1200px_the_sidebar_collapses_and_the_compact_picker_switches_boards() => OnBoard(async (window, hub) =>
    {
        hub.UpdateViewportWidth(1100);
        Settle(window);

        var sidebar = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "BoardSidebar", StringComparison.Ordinal));
        var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(c => string.Equals(c.Name, "BoardPicker", StringComparison.Ordinal));
        Assert.False(sidebar.IsEffectivelyVisible);
        Assert.True(picker.IsEffectivelyVisible);
        Assert.Equal((2, 0), (picker.ItemCount, picker.SelectedIndex));

        picker.SelectedIndex = 1;
        await hub.CatchUp;
        Settle(window);

        Assert.Equal(("Billing", 1), (hub.BoardName, picker.SelectedIndex));
    }, width: 1100, BoardSamples.Typical, BoardSamples.Typical with { Board = new BoardRowView("brd_2", "Billing", ["To Do"], "acme/billing") });

    [Fact]
    public Task At_1400px_the_sidebar_detail_panel_and_inline_peek_pane_render_cleanly() => OnBoard((window, hub) =>
    {
        var sidebar = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "BoardSidebar", StringComparison.Ordinal));
        Assert.True(sidebar.IsEffectivelyVisible);

        var card = hub.Columns.SelectMany(static c => c.Cards).First(static c => c.CanPeek);
        hub.SelectCard(card);
        hub.OpenPeek(card);
        Settle(window);

        var detail = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "BoardCardDetailRoot", StringComparison.Ordinal));
        var peek = window.GetVisualDescendants().OfType<EmbeddedTerminalPane>().Single(p => string.Equals(p.Name, "BoardPeekTerminal", StringComparison.Ordinal));
        Assert.True(detail.IsEffectivelyVisible);
        Assert.True(peek.IsEffectivelyVisible);
        return Task.CompletedTask;
    }, BoardSamples.Typical);

    private static Border ColumnBorder(Window window, Func<BoardColumnViewModel, bool> match) =>
        window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("board-column") && b.DataContext is BoardColumnViewModel col && match(col));

    private static async Task DropCardAsync(Window window, Border column, string cardId)
    {
        using var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText("aw.sindri.board.card:" + cardId));
        column.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, transfer, column, default, KeyModifiers.None));
        await Task.Delay(50, Token);
        Settle(window);
    }

    [Fact]
    public Task DetailStatusPicker_reverts_when_MoveTo_fails_and_column_drop_moves_stored_and_PR_only_cards_but_not_session_cards() => OnBoard(async (window, hub) =>
    {
        var stored = hub.Columns[0].Cards.Single(static c => c.IsDraggable);
        hub.SelectCard(stored);
        hub.ShowDetailPropertiesTab();
        Settle(window);

        var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(c => string.Equals(c.Name, "DetailStatusPicker", StringComparison.Ordinal));
        _server.BoardWriteError = new Kernel.Error("SND-CARD-409", Kernel.ErrorKind.Conflict, "stale version");
        picker.SelectedItem = "Done";
        await Task.Delay(50, Token);
        Settle(window);
        Assert.Equal(stored.Column, picker.SelectedItem as string);
        Assert.Contains("SND-CARD-409", stored.NoteText, StringComparison.Ordinal);

        _server.BoardWriteError = null;
        var doneColumn = ColumnBorder(window, static c => c.IsDone);
        await DropCardAsync(window, doneColumn, stored.Id);
        Assert.Equal("Done", stored.Column);

        var prOnly = hub.Columns.SelectMany(static c => c.Cards).First(static c => c.IsPrOnly);
        var prRef = prOnly.PrimaryPr;
        await DropCardAsync(window, doneColumn, prOnly.Id);
        var promoted = Assert.Single(hub.Columns.Single(static c => c.IsDone).Cards, c => string.Equals(c.PrimaryPr, prRef, StringComparison.Ordinal));
        Assert.False(promoted.IsPrOnly);

        var sessionOnly = hub.Columns.SelectMany(static c => c.Cards).Single(static c => c.IsSessionOnly);
        await DropCardAsync(window, doneColumn, sessionOnly.Id);
        Assert.Equal("In Progress", sessionOnly.Column);
    }, BoardSamples.Typical with
    {
        SessionOnly = [new BoardSessionOnlyCardView("sess:claude-code/s1", "In Progress", "Pinned live session", IssueKey: null, "claude-code", "running", ["claude-code/s1"])],
    });

    [Fact]
    public Task Quick_action_split_pill_renders_on_stored_and_PR_only_cards_and_hides_on_session_only_cards() => OnBoard(async (window, hub) =>
    {
        var stored = Card(window, "crd_1");
        Assert.Contains(Actions(stored), b => string.Equals(AutomationProperties.GetName(b), "Move to In Review", StringComparison.Ordinal));
        Assert.Contains(Actions(stored), b => string.Equals(AutomationProperties.GetName(b), Labels.BoardQuickActionMenuName, StringComparison.Ordinal));

        var prOnly = Card(window, "acme/app#42");
        Assert.Contains(Actions(prOnly), b => string.Equals(AutomationProperties.GetName(b), "Move to Done", StringComparison.Ordinal));
        Assert.Contains(Actions(prOnly), b => string.Equals(AutomationProperties.GetName(b), Labels.BoardQuickActionMenuName, StringComparison.Ordinal));
        Assert.Contains(Actions(prOnly), b => string.Equals(AutomationProperties.GetName(b), Labels.BoardMoveToName, StringComparison.Ordinal));

        var sessionOnly = Card(window, "sess:claude-code/s1");
        Assert.DoesNotContain(Actions(sessionOnly), b => string.Equals(AutomationProperties.GetName(b), Labels.BoardQuickActionMenuName, StringComparison.Ordinal));
        Assert.DoesNotContain(Actions(sessionOnly), b => string.Equals(AutomationProperties.GetName(b), Labels.BoardMoveToName, StringComparison.Ordinal));

        var cardVm = hub.Columns[1].Cards.Single(static c => string.Equals(c.Id, "crd_1", StringComparison.Ordinal));
        hub.SelectCard(cardVm);
        Settle(window);

        var detailPrimary = window.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, "DetailQuickActionButton", StringComparison.Ordinal));
        var detailMenu = window.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, "DetailQuickActionMenuButton", StringComparison.Ordinal));
        Assert.True(detailPrimary.IsEffectivelyVisible && detailPrimary.IsEffectivelyEnabled);
        Assert.True(detailMenu.IsEffectivelyVisible && detailMenu.IsEffectivelyEnabled);

        await cardVm.SetHandsOff(on: true, Token);
        Settle(window);
        Assert.False(detailPrimary.IsEffectivelyEnabled);
        Assert.True(detailMenu.IsEffectivelyEnabled);
    }, BoardSamples.Typical with
    {
        SessionOnly = [new BoardSessionOnlyCardView("sess:claude-code/s1", "In Progress", "Pinned live session", IssueKey: null, "claude-code", "running", ["claude-code/s1"])],
    });

    [Fact]
    public Task Dragging_and_advancing_stored_and_PR_only_cards_from_Drafts_to_In_Review_and_In_Review_to_Done_works_in_the_board_view() => OnBoard(async (window, hub) =>
    {
        Assert.True(Action(Card(window, "acme/app#27481"), "Move to In Review").IsEffectivelyEnabled);
        Assert.True(Action(Card(window, "crd_draft"), "Move to In Review").IsEffectivelyEnabled);
        Assert.True(Action(Card(window, "crd_review"), "Move to Done").IsEffectivelyEnabled);

        await DropCardAsync(window, ColumnBorder(window, static c => c.IsReview), "acme/app#27481");
        var promoted = Assert.Single(hub.Columns.Single(static c => c.IsReview).Cards, static c => string.Equals(c.PrimaryPr, "acme/app#27481", StringComparison.Ordinal));
        Assert.False(promoted.IsPrOnly);
        Assert.DoesNotContain(hub.Columns.Single(static c => c.IsDrafts).Cards, static c => c.IsPrOnly);

        var storedDraftVm = hub.Columns.Single(static c => c.IsDrafts).Cards.Single(static c => string.Equals(c.Id, "crd_draft", StringComparison.Ordinal));
        await storedDraftVm.RunPrimaryQuickActionAsync(Token);
        Settle(window);
        Assert.Equal("In Review", storedDraftVm.Column);

        Assert.Equal(Labels.RailStart, promoted.PrimaryQuickActionLabel);   // no agent on it: the move is in the menu
        await promoted.ExecuteQuickActionAsync(promoted.QuickActionMenuItems.First(static a => a.Kind == BoardCardQuickActionKind.MoveToColumn), Token);
        await promoted.ConfirmAdvanceAsync(Token);   // its PR is open, so it asks (#6340)
        Settle(window);
        Assert.Equal("Done", promoted.Column);

        await DropCardAsync(window, ColumnBorder(window, static c => c.IsDone), "crd_review");
        Assert.Contains(hub.Columns.Single(static c => c.IsDone).Cards, static c => string.Equals(c.Id, "crd_review", StringComparison.Ordinal));
    }, new ComposedBoardView(
        new BoardRowView("brd_6", "Web App", ["Backlog", "To Do", "In Progress", "Drafts", "In Review", "Done"], "acme/app"),
        [
            BoardSamples.Card("crd_draft", "Drafts", "Stored draft card", BoardSamples.Pr(101, "Stored draft card", draft: true), sessions: 1),
            BoardSamples.Card("crd_review", "In Review", "Stored review card", BoardSamples.Pr(102, "Stored review card"), sessions: 1),
        ],
        [
            BoardSamples.PrOnly(BoardSamples.Pr(27481, "Unified multi-subscription turn execution", draft: true)),
        ],
        LeftBehind: 0,
        BoardSamples.Github));

    [Fact]
    public Task Inline_workflow_run_status_chip_renders_on_board_cards_for_running_and_failed_runs() => OnBoard((window, _) =>
    {
        var runningCard = Card(window, "crd_run");
        var runningChip = runningCard.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("board-run-chip"));
        Assert.True(runningChip.IsEffectivelyVisible);
        Assert.Contains("running", runningChip.Classes, StringComparer.Ordinal);
        Assert.Equal("⚡ Running stage-todo-design…", AutomationProperties.GetName(runningChip));

        var failedCard = Card(window, "crd_fail");
        var failedChip = failedCard.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("board-run-chip"));
        Assert.True(failedChip.IsEffectivelyVisible);
        Assert.Contains("error", failedChip.Classes, StringComparer.Ordinal);
        Assert.Equal("✕ Failed stage-in-progress-build: SND-GRAPH-133 missing field", AutomationProperties.GetName(failedChip));
        Assert.Contains("SND-GRAPH-133 missing field", ToolTip.GetTip(failedChip) as string, StringComparison.Ordinal);
        return Task.CompletedTask;
    }, BoardSamples.Board(
        [
            BoardSamples.Card("crd_run", "In Progress", "Design flow") with
            {
                LatestRun = new BoardCardRunSummaryView("stage-todo-design@1:1", "stage-todo-design", "running", Error: null, BoardSamples.Noon),
            },
            BoardSamples.Card("crd_fail", "In Progress", "Build flow") with
            {
                LatestRun = new BoardCardRunSummaryView("stage-in-progress-build@1:2", "stage-in-progress-build", "failed", "SND-GRAPH-133 missing field", BoardSamples.Noon, BoardSamples.Noon),
            },
        ],
        [],
        leftBehind: 0,
        BoardSamples.Github));

    [Theory]
    [InlineData("SND-GRAPH-133 missing field", null, "SND-GRAPH-133 missing field")]
    [InlineData(null, "Build proven PR from the implementation plan", "reason unavailable")]
    public Task Narrow_failed_card_shows_reason_and_next_action_without_hover(string? error, string? step, string expected) => OnBoard((window, _) =>
    {
        var card = Card(window, "crd_fail");
        card.Width = 220;
        Settle(window);

        var visible = card.GetVisualDescendants().OfType<TextBlock>().Where(static text => text.IsEffectivelyVisible).ToArray();
        Assert.Contains(visible, text => text.Text?.Contains(expected, StringComparison.OrdinalIgnoreCase) == true
            && text.TextWrapping == TextWrapping.Wrap && text.TextTrimming == TextTrimming.None
            && text.Bounds.Width is > 0 and <= 220 && text.Bounds.Height > 0);
        Assert.Contains(visible, static text => text.Text?.Contains("Open run", StringComparison.OrdinalIgnoreCase) == true);
        return Task.CompletedTask;
    }, BoardSamples.Board(
        [
            BoardSamples.Card("crd_fail", "In Progress", "Build flow") with
            {
                LatestRun = new BoardCardRunSummaryView("stage-in-progress-build@1:2", "stage-in-progress-build", "failed", error, BoardSamples.Noon, BoardSamples.Noon, CurrentStepTitle: step),
            },
        ],
        [],
        leftBehind: 0,
        BoardSamples.Github));

    [Fact]
    public Task Selecting_a_waiting_workflow_card_opens_live_chat_and_question_banner_in_the_side_rail() => OnBoard((window, hub) =>
    {
        var waiting = hub.Columns[1].Cards.Single();
        hub.SelectCard(waiting);
        Settle(window);

        var detail = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "BoardCardDetailRoot", StringComparison.Ordinal));
        var banner = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "DetailWaitingBanner", StringComparison.Ordinal));
        var question = window.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => string.Equals(t.Name, "DetailWaitingQuestionText", StringComparison.Ordinal));
        var chat = window.GetVisualDescendants().OfType<EmbeddedTerminalPane>().Single(p => string.Equals(p.Name, "DetailChatTerminal", StringComparison.Ordinal));
        Assert.Contains("chat-open", detail.Classes, StringComparer.Ordinal);
        Assert.True(banner.IsEffectivelyVisible);
        Assert.Equal("Should we raise Display LineHeight to 52?", question.Text);
        Assert.True(chat.IsEffectivelyVisible);

        hub.ShowDetailPropertiesTab();
        Settle(window);
        Assert.False(chat.IsEffectivelyVisible);
        var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(c => string.Equals(c.Name, "DetailStatusPicker", StringComparison.Ordinal));
        Assert.True(picker.IsEffectivelyVisible);
        return Task.CompletedTask;
    }, BoardSamples.Board(
        [
            BoardSamples.Card("crd_wait", "In Progress", "Fix Healthy descender", issue: "GH-5430") with
            {
                Sessions = ["antigravity/snd-LCH-00000000000000000000000000000001"],
                LatestRun = new BoardCardRunSummaryView(
                    "stage-todo-design@3:1",
                    "stage-todo-design",
                    "waiting",
                    Error: null,
                    BoardSamples.Noon,
                    EndedAt: null,
                    WaitingQuestion: "Should we raise Display LineHeight to 52?",
                    LaunchSession: "antigravity/snd-LCH-00000000000000000000000000000001"),
            },
        ],
        [],
        leftBehind: 0,
        BoardSamples.Github));

    // #6533: the terminal asked for at least 200 px. A child taller than its slot is drawn centred on it, so with a tall header the terminal drew over the status line above it.
    [Fact]
    public Task With_a_tall_header_the_cards_terminal_starts_below_its_status_line() => OnBoard((window, hub) =>
    {
        hub.SelectCard(hub.Columns[1].Cards.Single());
        Settle(window);

        var status = window.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "DetailChatStatus", StringComparison.Ordinal));
        var chat = window.GetVisualDescendants().OfType<EmbeddedTerminalPane>().Single(p => string.Equals(p.Name, "DetailChatTerminal", StringComparison.Ordinal));
        var statusEnd = status.TranslatePoint(new Point(0, status.Bounds.Height), window)!.Value.Y;   // why: the line is in the window
        var chatStart = chat.TranslatePoint(default, window)!.Value.Y;   // why: the terminal is in the window
        Assert.True(status.IsEffectivelyVisible);
        Assert.True(chat.IsEffectivelyVisible);
        Assert.True(chatStart >= statusEnd, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the terminal starts at {chatStart}, and its status line ends at {statusEnd}"));

        // A title is often a whole first message: the panel shows 4 lines of it and says the rest in its tooltip, so the terminal keeps its room.
        var title = window.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "DetailCardTitle", StringComparison.Ordinal));
        Assert.True(chat.Bounds.Height >= 200, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the terminal is {chat.Bounds.Height} px high"));
        Assert.Equal(4, title.MaxLines);
        Assert.Equal(hub.SelectedCard!.DisplayTitle, ToolTip.GetTip(title));   // why: a card is selected above
        Assert.Equal(hub.SelectedCard.DisplayTitle, AutomationProperties.GetName(title));
        return Task.CompletedTask;
    }, BoardSamples.Board(
        [
            // The title wraps to many lines, as a long step list does: the header takes most of the 800 px.
            BoardSamples.Card("crd_wait", "In Progress", string.Join(' ', Enumerable.Repeat("a tall header", 80)), issue: "GH-5430") with
            {
                Sessions = ["antigravity/snd-LCH-00000000000000000000000000000001"],
                LatestRun = new BoardCardRunSummaryView(
                    "stage-todo-design@3:1",
                    "stage-todo-design",
                    "waiting",
                    Error: null,
                    BoardSamples.Noon,
                    EndedAt: null,
                    WaitingQuestion: "Should we raise Display LineHeight to 52?",
                    LaunchSession: "antigravity/snd-LCH-00000000000000000000000000000001"),
            },
        ],
        [],
        leftBehind: 0,
        BoardSamples.Github));

    private static void ClickCard(Border card) => Press(card, card);

    private static void Press(Border card, Control source) =>
        source.RaiseEvent(new PointerPressedEventArgs(
            source,
            new Pointer(0, PointerType.Mouse, isPrimary: true),
            card,
            default,
            0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
            KeyModifiers.None));

    [Fact]
    public Task Clicking_a_card_without_a_live_session_after_opening_a_live_session_card_opens_the_side_rail() => OnBoard((window, hub) =>
    {
        var liveBorder = Card(window, "crd_live");
        var plainBorder = Card(window, "crd_plain");
        var detail = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "BoardCardDetailRoot", StringComparison.Ordinal));

        ClickCard(liveBorder);
        Settle(window);
        Assert.Equal((true, true, true), (hub.HasSelectedCard, hub.HasDetailChat, detail.IsEffectivelyVisible));

        // Close the side rail, then click a card without a live session
        hub.CloseDetail();
        Settle(window);
        Assert.False(detail.IsEffectivelyVisible);

        ClickCard(plainBorder);
        Settle(window);
        Assert.Equal((true, true, false, true), (hub.HasSelectedCard, hub.HasDetailChat, hub.ShowDetailProperties, detail.IsEffectivelyVisible));

        // Switch directly from the live-session card to the no-session card via real pointer clicks
        ClickCard(liveBorder);
        Settle(window);
        Assert.True(hub.HasDetailChat);

        ClickCard(plainBorder);
        Settle(window);
        Assert.Equal((true, true, false, true), (hub.HasSelectedCard, hub.HasDetailChat, hub.ShowDetailProperties, detail.IsEffectivelyVisible));
        return Task.CompletedTask;
    }, BoardSamples.Board(
        [
            BoardSamples.Card("crd_live", "In Progress", "Active agent task", sessions: 1, rexBlocks: ["blk_live"]),
            BoardSamples.Card("crd_plain", "To Do", "Backlog metadata card"),
        ],
        [],
        leftBehind: 0,
        BoardSamples.Github));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pointer_wheel_over_BoardCardDetailPanel_scrolls_normal_and_alternate_screen_tmux_chat(bool altScreen)
    {
        var connector = DetailChatConnector(altScreen);
        var board = BoardSamples.Board([BoardSamples.Card("crd_chat", "In Progress", "Scrollable agent chat", sessions: 1)], [], leftBehind: 0, BoardSamples.Github);
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(board);
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), connector);
            await hub.Refresh(_url, Token);
            var panel = new BoardCardDetailPanel { DataContext = hub };
            var window = new Window { Content = panel, Width = 520, Height = 720 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                await Task.Delay(50, Token);
                Settle(window);

                var origin = panel.ChatTerminal.TranslatePoint(new Point(panel.ChatTerminal.Bounds.Width / 2, panel.ChatTerminal.Bounds.Height / 2), window)
                    ?? throw new InvalidOperationException("ChatTerminal is not laid out");
                window.MouseWheel(origin, new Vector(0, 1));
                window.MouseWheel(origin, new Vector(0, -1));
                for (var i = 0; i < 200 && !connector.Sent.Where(static m => m.Contains("\"scroll\"", StringComparison.Ordinal) || m.Contains("\"wheel\"", StringComparison.Ordinal)).Skip(1).Any(); i++)
                {
                    await Task.Delay(10, Token);   // the second tick waits for the end of the wheel's 16 ms window
                }

                Settle(window);
                AssertDetailWheelMessages(connector.Sent, altScreen);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
    }

    [Fact]
    public Task Moving_a_card_via_the_Move_menu_does_not_open_its_drawer() => OnBoard((window, hub) =>
    {
        var card = Card(window, "crd_1");
        var moveButton = Action(card, Labels.BoardMoveToName);
        moveButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        var item = window.GetVisualDescendants().OfType<MenuItem>().First(static m => string.Equals(m.Header as string, "In Review", StringComparison.Ordinal));
        var topLevel = TopLevel.GetTopLevel(item) ?? throw new InvalidOperationException("MenuItem is not attached to a TopLevel");
        var center = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), topLevel)
            ?? throw new InvalidOperationException("MenuItem is not laid out");
        topLevel.MouseDown(center, MouseButton.Left);
        topLevel.MouseUp(center, MouseButton.Left);
        Settle(window);

        Assert.Equal("In Review", Assert.Single(hub.Columns, static c => c.Cards.Any(static x => string.Equals(x.Id, "crd_1", StringComparison.Ordinal))).Name);
        Assert.Null(hub.SelectedCard);
        return Task.CompletedTask;
    }, BoardSamples.Board([_withoutPr], [], leftBehind: 0, BoardSamples.Github));

    [Fact]
    public Task A_press_on_a_cards_title_opens_its_drawer() => OnBoard((window, hub) =>
    {
        var card = Card(window, "crd_1");
        Press(card, card.GetVisualDescendants().OfType<TextBlock>().First(static t => t.Classes.Contains("body-strong")));
        Settle(window);

        Assert.Equal("crd_1", hub.SelectedCard?.Id);
        return Task.CompletedTask;
    }, BoardSamples.Board([_withoutPr], [], leftBehind: 0, BoardSamples.Github));

    // A menu in a window of its own, as on the desktop, hands its press up to the card. The headless menu does not.
    [Fact]
    public Task A_press_from_outside_the_card_does_not_open_its_drawer() => OnBoard((window, hub) =>
    {
        var card = Card(window, "crd_1");
        card.AddHandler(InputElement.PointerPressedEvent, static (_, e) => e.Source = new MenuItem(), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ClickCard(card);
        Settle(window);

        Assert.Null(hub.SelectedCard);
        return Task.CompletedTask;
    }, BoardSamples.Board([_withoutPr], [], leftBehind: 0, BoardSamples.Github));

    private static FakeTerminalConnector DetailChatConnector(bool altScreen)
    {
        const string ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";
        var frame = altScreen
            ? """{"t":"frame","seq":1,"rows":["alt 1","alt 2","alt 3","alt 4","alt 5"],"cursor":{"x":0,"y":0},"w":80,"h":5,"alt":1,"inMode":0,"dead":0,"back":0,"hist":0}"""
            : """{"t":"frame","seq":1,"rows":["row 1","row 2","row 3","row 4","row 5"],"cursor":{"x":0,"y":0},"w":80,"h":5,"alt":0,"inMode":0,"dead":0,"back":0,"hist":40}""";
        return new FakeTerminalConnector { Script = [ready, frame], StaysOpen = true };
    }

    private static void AssertDetailWheelMessages(IReadOnlyList<string> sent, bool altScreen)
    {
        if (altScreen)
        {
            Assert.Contains(sent, static m => m.Contains("\"t\":\"wheel\"", StringComparison.Ordinal) && m.Contains("\"delta\":3", StringComparison.Ordinal));
            Assert.Contains(sent, static m => m.Contains("\"t\":\"wheel\"", StringComparison.Ordinal) && m.Contains("\"delta\":-3", StringComparison.Ordinal));
        }
        else
        {
            Assert.Contains(sent, static m => string.Equals(m, """{"t":"scroll","back":3}""", StringComparison.Ordinal));
            Assert.Contains(sent, static m => string.Equals(m, """{"t":"scroll","back":0}""", StringComparison.Ordinal));
        }
    }

    [Fact]
    public Task Details_open_at_their_top()
    {
        var notes = string.Join('\n', Enumerable.Repeat("line", 80));
        var first = BoardSamples.Card("crd_1", "To Do", "First");
        var second = BoardSamples.Card("crd_2", "To Do", "Second");
        first = first with { Card = first.Card with { Notes = notes } };
        second = second with { Card = second.Card with { Notes = notes } };

        return OnBoard(async (window, hub) =>
        {
            var cards = hub.Columns.First(static c => c.Cards.Count > 0).Cards;
            hub.SelectCard(cards[0]);
            hub.ShowDetailPropertiesTab();
            Settle(window);

            var viewer = window.GetVisualDescendants().OfType<ScrollViewer>()
                .Single(static s => string.Equals(s.Name, "DetailPropertiesSection", StringComparison.Ordinal));
            viewer.Offset = new Vector(0, 300);
            Settle(window);
            Assert.True(viewer.Offset.Y > 0);

            await ARefreshKeepsThePlace(window, hub, viewer, first, second);

            hub.SelectCard(cards[1]);
            hub.ShowDetailPropertiesTab();
            Settle(window);
            Assert.Equal(0, viewer.Offset.Y);

            viewer.Offset = new Vector(0, 300);
            Settle(window);
            Assert.True(viewer.Offset.Y > 0);

            hub.ShowDetailChatTab();
            Settle(window);
            hub.ShowDetailPropertiesTab();
            Settle(window);
            Assert.Equal(0, viewer.Offset.Y);
        }, BoardSamples.Board([first, second], [], leftBehind: 0, BoardSamples.Github));
    }

    // a refresh that changes the same card keeps the person's place
    private async Task ARefreshKeepsThePlace(Window window, BoardHubViewModel hub, ScrollViewer viewer, BoardCardView first, BoardCardView second)
    {
        var kept = viewer.Offset.Y;
        _server.SeedBoards(BoardSamples.Board([first with { Card = first.Card with { Title = "Renamed" } }, second], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        Settle(window);
        Assert.Equal("Renamed", hub.SelectedCard?.Title);
        Assert.Equal(kept, viewer.Offset.Y);
    }
}
