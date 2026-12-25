using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Ph4b Clawban UI Parity tests: left sidebar (boards + live agents + add board + collapse under 1200 px), stats strip + live filter, 5-column accents + collapse + inline quick-add, card move, live Hands-off, detail panel, and inline Peek terminal.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardDetailPanelTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static readonly ComposedBoardView _clawbanBoard = new(
        new BoardRowView("brd_trailhead", "Trailhead", ["Backlog", "To Do", "In Progress", "In Review", "Done"], "acme/trailhead"),
        [
            BoardSamples.Card("crd_backlog", "Backlog", "Share a trip by read-only link", issue: "TRL-11"),
            BoardSamples.Card("crd_todo", "To Do", "Trip planner dates and route", issue: "TRL-9"),
            BoardSamples.Card("crd_prog", "In Progress", "Weather forecast for trip dates", issue: "TRL-7", sessions: 1, rexBlocks: ["blk_7"]),
            BoardSamples.Card("crd_rev", "In Review", "Trail elevation chart", BoardSamples.Pr(31, "Trail elevation chart", review: "waiting", ci: "pass") with { Additions = 288, Deletions = 14 }, issue: "TRL-4", sessions: 1, rexBlocks: ["blk_4"]),
            BoardSamples.Card("crd_done", "Done", "Sign in with email links", BoardSamples.Pr(25, "Sign in with email links", review: "approved", ci: "pass"), issue: "TRL-5"),
        ],
        [
            BoardSamples.PrOnly(BoardSamples.Pr(34, "Search filters", review: "waiting", ci: "fail", radar: "ci_failing_idle") with { Additions = 342, Deletions = 51 }, "blk_34"),
        ],
        LeftBehind: 1,
        BoardSamples.Github);

    private static readonly ComposedBoardView _choresBoard = new(
        new BoardRowView("brd_chores", "Chores", ["To Do", "In Progress", "Done"], Repo: null),
        [BoardSamples.Card("crd_c1", "To Do", "Rotate staging keys")],
        [],
        LeftBehind: 0,
        BoardSamples.Github);

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardHubViewModel> Shown(params ComposedBoardView[] boards)
    {
        _server.SeedBoards(boards.Length > 0 ? boards : [_clawbanBoard, _choresBoard]);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        return hub;
    }

    [Fact]
    public async Task Five_columns_carry_their_Clawban_role_accents_and_collapse_independently()
    {
        var hub = await Shown();

        Assert.Equal(["Backlog", "To Do", "In Progress", "In Review", "Done"], hub.Columns.Select(static c => c.Name), StringComparer.Ordinal);
        Assert.True(hub.Columns[1].IsTodo);
        Assert.True(hub.Columns[2].IsInProgress);
        Assert.True(hub.Columns[3].IsReview);
        Assert.True(hub.Columns[4].IsDone);

        hub.Columns[0].ToggleCollapsed();
        Assert.Equal((true, false), (hub.Columns[0].IsCollapsed, hub.Columns[1].IsCollapsed));
        hub.Columns[0].ToggleCollapsed();
        Assert.False(hub.Columns[0].IsCollapsed);
    }

    [Fact]
    public async Task Stats_strip_reports_running_needs_you_open_and_PR_counts_and_live_filter_narrows_cards()
    {
        var hub = await Shown();

        Assert.Equal((1, "Running 1", 2, "Needs you: 2", 5, "5 open", 2, 1, "2 PRs open · 1 failing", "acme/trailhead"),
            (hub.RunningCount, hub.RunningText, hub.NeedsYouCount, hub.NeedsYouText, hub.OpenCount, hub.OpenCountText, hub.OpenPrCount, hub.FailingPrCount, hub.PrSummaryText, hub.RepoPillText));

        hub.FilterQuery = "TRL-7";
        Assert.Equal(1, hub.VisibleCards);
        Assert.Equal("Weather forecast for trip dates", hub.Columns.SelectMany(static c => c.Cards).Single().Title);

        hub.ClearFilter();
        Assert.Equal(6, hub.VisibleCards);
    }

    [Fact]
    public async Task Sidebar_lists_boards_and_live_Rex_agents_and_collapses_below_1200px()
    {
        var hub = await Shown();

        Assert.Equal((true, false, 2, 3), (hub.IsSidebarVisible, hub.ShowsCompactPicker, hub.Boards.Count, hub.SidebarAgents.Count));
        Assert.Equal((true, 6, 2), (hub.Boards[0].IsSelected, hub.Boards[0].CardCount, hub.Boards[0].NeedsYouCount));

        hub.SelectAgentEntry(hub.SidebarAgents[0]);
        Assert.Equal(hub.SidebarAgents[0].CardId, hub.SelectedCard?.Id);

        hub.UpdateViewportWidth(1150);
        Assert.Equal((false, true), (hub.IsSidebarVisible, hub.ShowsCompactPicker));

        hub.UpdateViewportWidth(1280);
        Assert.Equal((true, false), (hub.IsSidebarVisible, hub.ShowsCompactPicker));
    }

    [Fact]
    public async Task Inline_add_board_creates_and_selects_the_new_board()
    {
        var hub = await Shown();
        hub.BeginAddBoard();
        hub.NewBoardName = "Mobile";
        hub.NewBoardRepo = "acme/mobile";

        await hub.SubmitAddBoard(Token);

        Assert.False(hub.IsAddingBoard);
        Assert.Equal("Mobile", hub.BoardName);
        Assert.Equal(3, hub.Boards.Count);
        Assert.Contains("create-board Mobile", _server.BoardCallLog, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Inline_add_card_creates_a_card_in_the_column_and_falls_back_cleanly_on_404()
    {
        var hub = await Shown();
        var todo = hub.Columns[1];
        todo.BeginAddCard();
        todo.NewCardTitle = "Packing checklist";

        await hub.SubmitAddCard(todo, Token);

        Assert.Contains(todo.Cards, static c => string.Equals(c.Title, "Packing checklist", StringComparison.Ordinal));
        Assert.Contains("add-card brd_trailhead|To Do|Packing checklist", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.True(_server.AddedCards[^1].TitleMayNameIssue, "the add box lets the server read a pasted issue (#5952)");

        // Bare HTTP 404 (SindriUiErrors.BadStatus "... answered 404") when server predates #5465/#5466 falls back optimistically
        _server.BoardWriteError = SindriUiErrors.BadStatus.With("/sindri/board-cards answered 404");
        todo.BeginAddCard();
        todo.NewCardTitle = "Unmapped route fallback card";
        await hub.SubmitAddCard(todo, Token);
        Assert.Contains(todo.Cards, static c => string.Equals(c.Title, "Unmapped route fallback card", StringComparison.Ordinal));
        Assert.False(todo.IsAddingCard);

        var added = todo.Cards.Single(static c => string.Equals(c.Title, "Unmapped route fallback card", StringComparison.Ordinal));
        _server.BoardWriteError = SindriUiErrors.BadStatus.With("/sindri/board-cards/move answered 404");
        await added.MoveTo("In Progress", Token);
        Assert.Equal("In Progress", added.Column);

        _server.BoardWriteError = SindriUiErrors.BadStatus.With("/sindri/board-cards/hands-off answered 404");
        await added.SetHandsOff(on: true, Token);
        Assert.True(added.IsHandsOff);

        // Structured server 404 (ErrorKind.NotFound, e.g. SND-BOARD-404) is NOT swallowed and preserves the draft title
        _server.BoardWriteError = new Error("SND-BOARD-404", ErrorKind.NotFound, "no such board");
        todo.BeginAddCard();
        todo.NewCardTitle = "Keep my draft";
        await hub.SubmitAddCard(todo, Token);
        Assert.True(todo.IsAddingCard);
        Assert.Equal("Keep my draft", todo.NewCardTitle);
        Assert.DoesNotContain(todo.Cards, static c => string.Equals(c.Title, "Keep my draft", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Detail_panel_edits_metadata_moves_card_and_toggles_Hands_off_live()
    {
        var hub = await Shown();
        var card = hub.Columns[1].Cards.Single();   // crd_todo in To Do

        hub.SelectCard(card);
        Assert.Equal((true, true), (hub.HasSelectedCard, card.IsSelected));

        card.Priority = "High";
        card.DueText = "Dec 7";
        card.LabelsText = "feature, mobile";
        card.Notes = "Double-check offline storage.";

        Assert.Contains(card.Chips, static c => string.Equals(c.Text, "high", StringComparison.Ordinal));
        Assert.Contains(card.Chips, static c => string.Equals(c.Text, "feature", StringComparison.Ordinal));
        Assert.Contains(card.Chips, static c => string.Equals(c.Text, "Dec 7", StringComparison.Ordinal));
        Assert.Equal("Double-check offline storage.", card.Notes);

        await card.MoveTo("In Progress", Token);
        Assert.Equal("In Progress", card.Column);
        Assert.Contains("move-card crd_todo|In Progress", _server.BoardCallLog, StringComparer.Ordinal);

        await card.SetHandsOff(on: true, Token);
        Assert.True(card.IsHandsOff);
        Assert.Contains("hands-off crd_todo|on", _server.BoardCallLog, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Moving_a_PR_only_card_promotes_it_into_a_stored_card_and_Escape_closes_Peek_before_Detail()
    {
        var hub = await Shown();
        var prOnly = hub.Columns[3].Cards.Single(static c => c.IsPrOnly);

        hub.SelectCard(prOnly);
        hub.OpenPeek(prOnly);
        Assert.Equal((true, true), (hub.HasSelectedCard, hub.HasPeek));
        Assert.Equal("blk_34", hub.PeekTerminal.Target?.RexBlock);

        Assert.True(hub.HandleEscape());
        Assert.Equal((true, false), (hub.HasSelectedCard, hub.HasPeek));

        // Moving the selected PR-only card promotes it to a stored card linked to the PR and keeps the detail panel open on it
        await prOnly.MoveTo("Done", Token);
        Assert.Contains("add-card brd_trailhead|In Review|Search filters|acme/app#34", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Contains("move-card crd_new_1|Done", _server.BoardCallLog, StringComparer.Ordinal);
        var promoted = Assert.Single(hub.Columns[4].Cards, static c => string.Equals(c.PrimaryPr, "acme/app#34", StringComparison.Ordinal));
        Assert.False(promoted.IsPrOnly);
        Assert.Same(promoted, hub.SelectedCard);
        Assert.DoesNotContain(hub.Columns.SelectMany(static c => c.All), static c => c.IsPrOnly);

        Assert.True(hub.HandleEscape());
        Assert.Equal((false, false), (hub.HasSelectedCard, hub.HasPeek));
    }

    [Fact]
    public async Task Needs_you_jump_opens_the_first_attention_card_in_the_detail_panel()
    {
        var hub = await Shown();

        hub.JumpToFirstNeedsYou();

        Assert.NotNull(hub.SelectedCard);
        Assert.True(hub.SelectedCard.IsWaiting || hub.SelectedCard.IsFailed || hub.SelectedCard.IsLeftBehind);
    }

    [Fact]
    public async Task Start_card_sends_valid_CreateItem_fields_and_surfaces_move_failures()
    {
        var hub = await Shown();
        var card = hub.Columns[1].Cards.Single();   // crd_todo (TRL-9) on acme/trailhead
        card.Notes = "Check timezone edge case";

        await card.Start(Token);

        var created = Assert.Single(_server.Created);
        Assert.Equal("Trip planner dates and route", created.Title);
        Assert.Null(created.Repo);
        Assert.Null(created.Link);
        Assert.Equal("[TRL-9] Check timezone edge case", created.Body);
        Assert.Equal("In Progress", card.Column);
        Assert.Equal(1, hub.RunningCount);   // transient IsStarting clears so RunningCount never stays elevated

        // A non-404 move failure after CreateItem succeeds must surface on the card instead of being swallowed
        var backlog = hub.Columns[0].Cards.Single();
        _server.BoardWriteError = new Error("SND-CARD-409", ErrorKind.Conflict, "stale card version");
        await backlog.Start(Token);
        Assert.Contains("SND-CARD-409", backlog.NoteText, StringComparison.Ordinal);
    }

    [Fact]
    public void BoardSignature_changes_when_repo_version_diff_stats_or_worktree_names_change()
    {
        var baseSig = BoardSignature.Of(_clawbanBoard);
        Assert.NotEqual(baseSig, BoardSignature.Of(_clawbanBoard with { Board = _clawbanBoard.Board with { Repo = "acme/other" } }), StringComparer.Ordinal);

        var bumpedCard = _clawbanBoard.Cards![3] with { Card = _clawbanBoard.Cards[3].Card with { Version = 9 } };
        Assert.NotEqual(baseSig, BoardSignature.Of(_clawbanBoard with { Cards = [.. _clawbanBoard.Cards.Select((c, i) => i == 3 ? bumpedCard : c)] }), StringComparer.Ordinal);

        var updatedPr = _clawbanBoard.Cards[3] with { Pr = _clawbanBoard.Cards[3].Pr! with { Additions = 999 } };
        Assert.NotEqual(baseSig, BoardSignature.Of(_clawbanBoard with { Cards = [.. _clawbanBoard.Cards.Select((c, i) => i == 3 ? updatedPr : c)] }), StringComparer.Ordinal);

        var renamedWt = _clawbanBoard.Cards[2] with { Worktrees = ["wt_renamed"] };
        Assert.NotEqual(baseSig, BoardSignature.Of(_clawbanBoard with { Cards = [.. _clawbanBoard.Cards.Select((c, i) => i == 2 ? renamedWt : c)] }), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Collapsed_short_labels_are_distinct_and_OpenPeek_connects_using_agent_provider_not_rex()
    {
        var connector = new FakeTerminalConnector { StaysOpen = true };
        var rexOnly = BoardSamples.Card("crd_rex_only", "In Progress", "Rex block only", sessions: 0, rexBlocks: ["blk_only"]);
        _server.SeedBoards(_clawbanBoard with { Cards = [.. _clawbanBoard.Cards!, rexOnly] });
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), connector);
        await hub.Refresh(_url, Token);

        Assert.Equal(["Bac", "ToDo", "InP", "InR", "Done"], hub.Columns.Select(static c => c.ShortLabel), StringComparer.Ordinal);

        // Card with BOTH PrimarySessionId and RexBlock connects with agent provider ("claude-code"), never "rex"
        var prog = hub.Columns[2].Cards.Single(static c => string.Equals(c.Id, "crd_prog", StringComparison.Ordinal));
        hub.OpenPeek(prog);
        await Task.Delay(50, Token);
        var open = Assert.Single(connector.Opens);
        Assert.Equal("claude-code", open.Provider);
        Assert.Equal(prog.PrimarySessionId, open.Id);
        Assert.Equal(ViewModels.Agents.TerminalState.Attached, hub.PeekTerminal.State);
        hub.ClosePeek();
        Assert.Null(hub.PeekTerminal.Target);

        // Card with RexBlock only (no linked session) reports CantAttach cleanly without opening a 404 "rex" socket
        var rexOnlyCard = hub.Columns[2].Cards.Single(static c => string.Equals(c.Id, "crd_rex_only", StringComparison.Ordinal));
        hub.OpenPeek(rexOnlyCard);
        Assert.Equal(ViewModels.Agents.TerminalState.CantAttach, hub.PeekTerminal.State);
        _ = Assert.Single(connector.Opens);
        hub.ClosePeek();
    }

    [Fact]
    public async Task SelectCard_auto_connects_side_rail_live_chat_for_waiting_workflow_session_and_closes_cleanly()
    {
        var connector = new FakeTerminalConnector { StaysOpen = true };
        const string sessionRef = "antigravity/snd-LCH-00000000000000000000000000000001";
        var waitingCard = BoardSamples.Card("crd_wait", "To Do", "#5430 Fix Healthy descender", issue: "GH-5430") with
        {
            Sessions = [sessionRef],
            LatestRun = new BoardCardRunSummaryView("stage-todo-design@3:1", "stage-todo-design", "waiting", Error: null, BoardSamples.Noon, EndedAt: null, WaitingQuestion: "Option A (LineHeight 52) or Option B?", LaunchSession: sessionRef),
        };
        _server.SeedBoards(_clawbanBoard with { Cards = [.. _clawbanBoard.Cards!, waitingCard] });
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), connector);
        await hub.Refresh(_url, Token);

        var card = hub.Columns[1].Cards.Single(static c => string.Equals(c.Id, "crd_wait", StringComparison.Ordinal));
        Assert.Equal((true, true, "Option A (LineHeight 52) or Option B?", true), (card.IsWaiting, card.IsRunChipWaiting, card.WaitingQuestion, card.HasLiveChatSession));
        Assert.Equal(("#5430", "Fix Healthy descender", "Fix Healthy descender #5430"), (card.DisplayIssueTag, card.DisplayTitle, card.DisplayHeading));
        var teamCard = new BoardCardViewModel(BoardSamples.Card("crd_team", "Backlog", "[Team 3] #5512 Agentic Workflow Lean Core", issue: "GH-5512"), new BoardCardPorts(static (_, _) => Task.FromResult<Error?>(null), static (_, _) => Task.FromResult(false)));
        Assert.Equal("[Team 3] Agentic Workflow Lean Core #5512", teamCard.DisplayHeading);

        hub.SelectCard(card);
        await Task.Delay(50, Token);

        Assert.Equal((true, true, false), (hub.HasDetailChat, hub.ShowDetailChat, hub.ShowDetailProperties));
        Assert.Equal("Fix Healthy descender #5430", hub.DetailTerminal.Target?.Name);
        var open = Assert.Single(connector.Opens);
        Assert.Equal(("antigravity", "snd-LCH-00000000000000000000000000000001", ViewModels.Agents.TerminalState.Attached), (open.Provider, open.Id, hub.DetailTerminal.State));

        Assert.True(await hub.FitDetailPane(64, 32));
        Assert.Equal(ViewModels.Agents.TerminalKeyFate.Sent, await hub.SendDetailKey("Enter", text: null));
        Assert.Contains(connector.Sent, static m => m.Contains("\"size\"", StringComparison.Ordinal) && m.Contains("64", StringComparison.Ordinal));
        Assert.Contains(connector.Sent, static m => m.Contains("Enter", StringComparison.Ordinal));

        hub.DetailTerminal.Press(ViewModels.Agents.TerminalCardButton.Jump);
        Assert.Contains("focus-session " + sessionRef, _server.BoardCallLog, StringComparer.Ordinal);

        AssertTabsSwitch(hub);

        hub.CloseDetail();
        Assert.Equal((false, false, false, string.Empty), (hub.HasSelectedCard, hub.HasDetailChat, hub.ShowDetailChat, hub.DetailChatStatusText));
        Assert.Null(hub.DetailTerminal.Target);
    }

    private static void AssertTabsSwitch(BoardHubViewModel hub)
    {
        hub.ShowDetailPropertiesTab();
        Assert.Equal((false, true), (hub.ShowDetailChat, hub.ShowDetailProperties));
        hub.ShowDetailChatTab();
        Assert.Equal((true, false), (hub.ShowDetailChat, hub.ShowDetailProperties));
    }

    [Fact]
    public async Task Selecting_a_card_without_a_live_session_after_a_live_session_card_keeps_the_side_rail_open_on_Details()
    {
        var connector = new FakeTerminalConnector { StaysOpen = true };
        _server.SeedBoards(_clawbanBoard);
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), connector);
        await hub.Refresh(_url, Token);

        var liveCard = hub.Columns[2].Cards.Single(static c => string.Equals(c.Id, "crd_prog", StringComparison.Ordinal));
        var plainCard = hub.Columns[1].Cards.Single(static c => string.Equals(c.Id, "crd_todo", StringComparison.Ordinal));
        Assert.True(liveCard.HasLiveChatSession);
        Assert.False(plainCard.HasLiveChatSession);

        // Open a card with a live session, close the side rail, then open a card without a live session
        hub.SelectCard(liveCard);
        Assert.Equal((true, true, true, false), (hub.HasSelectedCard, hub.HasDetailChat, hub.ShowDetailChat, hub.ShowDetailProperties));

        hub.CloseDetail();
        Assert.False(hub.HasSelectedCard);
        Assert.Null(hub.DetailTerminal.Target);

        hub.SelectCard(plainCard);
        Assert.Same(plainCard, hub.SelectedCard);
        Assert.Equal((true, false, false, true), (hub.HasSelectedCard, hub.HasDetailChat, hub.ShowDetailChat, hub.ShowDetailProperties));
        Assert.Null(hub.DetailTerminal.Target);

        // Switching directly from a live-session card to a card without a live session also keeps the side rail open
        hub.SelectCard(liveCard);
        Assert.Equal((true, true), (hub.HasSelectedCard, hub.HasDetailChat));

        hub.SelectCard(plainCard);
        Assert.Same(plainCard, hub.SelectedCard);
        Assert.Equal((true, false, false, true), (hub.HasSelectedCard, hub.HasDetailChat, hub.ShowDetailChat, hub.ShowDetailProperties));
        Assert.Null(hub.DetailTerminal.Target);
    }

    [Fact]
    public async Task When_a_selected_cards_live_session_ends_on_refresh_the_side_rail_stays_open_and_switches_to_Details()
    {
        var connector = new FakeTerminalConnector { StaysOpen = true };
        const string sessionRef = "antigravity/snd-LCH-00000000000000000000000000000002";
        var activeCard = BoardSamples.Card("crd_live", "In Progress", "Stream board state") with
        {
            Sessions = [sessionRef],
            LatestRun = new BoardCardRunSummaryView("stage-build@1:1", "stage-build", "running", Error: null, BoardSamples.Noon, EndedAt: null, WaitingQuestion: null, LaunchSession: sessionRef),
        };
        _server.SeedBoards(_clawbanBoard with { Cards = [.. _clawbanBoard.Cards!, activeCard] });
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), connector);
        await hub.Refresh(_url, Token);

        var card = hub.Columns[2].Cards.Single(static c => string.Equals(c.Id, "crd_live", StringComparison.Ordinal));
        hub.SelectCard(card);
        Assert.Equal((true, true, true, false), (hub.HasSelectedCard, hub.HasDetailChat, hub.ShowDetailChat, hub.ShowDetailProperties));

        // The session ends on the next refresh: the selected card stays open and falls back to Details
        var endedCard = activeCard with
        {
            Sessions = [],
            LatestRun = activeCard.LatestRun! with { Status = "succeeded", EndedAt = BoardSamples.Noon.AddMinutes(5), LaunchSession = null },
        };
        _server.SeedBoards(_clawbanBoard with { Cards = [.. _clawbanBoard.Cards!, endedCard] });
        await hub.Refresh(_url, Token);

        Assert.Same(card, hub.SelectedCard);
        Assert.Equal((true, false, false, true), (hub.HasSelectedCard, hub.HasDetailChat, hub.ShowDetailChat, hub.ShowDetailProperties));
        Assert.Null(hub.DetailTerminal.Target);
    }
}
