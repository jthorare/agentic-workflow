using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Setup;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Every stored card opens on its terminal: Start where no agent ran, the last screen with Resume where one ended (issue 6774, F8).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed partial class BoardCardRailTests
{
    private const string Session = "ses_0";
    private const string Ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";
    private const string Screen = """{"t":"frame","seq":1,"rows":["$ claude","All tests pass.","> "],"cursor":{"x":2,"y":2},"w":60,"h":3,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeTerminalConnector _connector = new() { Script = [Ready, Screen], StaysOpen = true };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardCardView Fresh => BoardSamples.Card("crd_1", "To Do", "Plan the route");

    private static BoardCardView Running => BoardSamples.Card("crd_1", "In Progress", "Plan the route", sessions: 1);

    private static BoardCardView Over => BoardSamples.Card("crd_1", "In Progress", "Plan the route");

    [Fact]
    public Task A_card_without_an_agent_opens_on_the_terminal_tab() => OnRail(Fresh, "rail-never-started", static (hub, panel, _) =>
    {
        Assert.Equal((true, true, false), (hub.HasDetailChat, hub.ShowDetailChat, hub.ShowDetailProperties));
        Assert.True(Named<Button>(panel, "DetailPropertiesTabButton").IsEffectivelyVisible);
        Assert.False(Named<ScrollViewer>(panel, "DetailPropertiesSection").IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_card_without_an_agent_offers_start_in_the_rail() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        var start = Named<Button>(panel, "DetailRailButton");
        Assert.Equal((true, Labels.RailStart), (start.IsEffectivelyVisible, (string?)start.Content));
        _ = Assert.Single(Buttons(panel, Labels.RailStart));

        Press(start);
        await Until(window, () => _server.Woken.Count == 1);

        var sent = Assert.Single(_server.Woken);
        Assert.Equal(("crd_1", "owner"), (sent.Card, sent.Source));
        Assert.Null(sent.Repo);
    });

    [Fact]
    public Task No_reply_box_shows_on_a_card_without_an_agent() => OnRail(Fresh, frame: null, static (hub, panel, _) =>
    {
        Assert.False(Named<StackPanel>(panel, "DetailReplySection").IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task No_box_shows_under_the_terminal() => OnRail(Running, frame: null, static (_, panel, _) =>
    {
        Assert.False(Named<StackPanel>(panel, "DetailReplySection").IsEffectivelyVisible);
        Assert.False(Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible);
        Assert.False(Named<Border>(panel, "DetailRailEmpty").IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task An_ended_card_keeps_its_last_screen_and_offers_resume() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);

        Assert.True(panel.ChatTerminal.IsEffectivelyVisible);
        Assert.NotEmpty(hub.DetailTerminal.Rows);
        Assert.Equal((true, Labels.RailResume), (Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible, (string?)Named<Button>(panel, "DetailRailResume").Content));
        Assert.False(Named<StackPanel>(panel, "DetailReplySection").IsEffectivelyVisible);
        FrameFile.Save(window, "rail-ended");
    });

    [Theory]
    [InlineData(RawInputModifiers.Control)]
    [InlineData(RawInputModifiers.Control | RawInputModifiers.Shift)]
    public Task A_paste_after_the_agent_ended_says_that_no_agent_runs(RawInputModifiers keys) => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        _ = panel.ChatTerminal.Focus(NavigationMethod.Tab);
        var sent = _connector.Sent.Count;

        window.KeyPressQwerty(PhysicalKey.V, keys);
        Settle(window);

        Assert.Equal(Labels.TerminalFileNoAgent, hub.DetailTerminal.AttachLine);
        Assert.Equal((0, sent), (_connector.Kept.Count, _connector.Sent.Count));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Resume_attaches_the_rail_to_the_same_conversation(bool byEnter) => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        _connector.Script = [Ready, Screen];
        Answer("resumed", Session);

        if (byEnter)
        {
            _ = panel.ChatTerminal.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        }
        else
        {
            Press(Named<Button>(panel, "DetailRailResume"));
        }

        await Until(window, () => _connector.Connected.Count == 2);

        Assert.Equal(_connector.Connected[0], _connector.Connected[1]);
        Assert.False(Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible);
    });

    [Fact]
    public Task Two_presses_resume_once() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        var held = new TaskCompletionSource<Result<CardWakeResult>>();
        _server.Wake = _ => held.Task;
        var button = Named<Button>(panel, "DetailRailResume");
        var (words, width) = ((string?)button.Content, button.Bounds.Width);

        Press(button);
        Settle(window);
        Press(button);
        Settle(window);

        Assert.Equal((words, width, false), ((string?)button.Content, button.Bounds.Width, button.IsEffectivelyEnabled));
        var sent = Assert.Single(_server.Woken);
        held.SetResult(new CardWakeResult(sent.RequestId, "resumed", Session: Session));
    });

    [Fact]
    public Task The_rail_takes_typing_right_after_a_resume() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        _connector.Script = [Ready, Screen];
        Answer("resumed", Session);
        var sent = _connector.Sent.Count;

        Press(Named<Button>(panel, "DetailRailResume"));
        await Until(window, () => panel.ChatTerminal.IsKeyboardFocusWithin);
        window.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.None);
        window.KeyTextInput("q");
        await Until(window, () => _connector.Sent.Skip(sent).Any(static m => m.Contains("\"q\"", StringComparison.Ordinal)));

        Assert.Contains(_connector.Sent.Skip(sent), static m => m.Contains("\"q\"", StringComparison.Ordinal));
    });

    [Fact]
    public Task Closing_and_opening_the_card_keeps_the_session() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        var card = hub.SelectedCard;
        hub.CloseDetail();
        Settle(window);
        hub.SelectCard(card);
        await Until(window, () => _connector.Connected.Count == 2);

        Assert.Equal(_connector.Connected[0], _connector.Connected[1]);
        Assert.Empty(_server.Woken);
    });

    [Fact]
    public Task An_ended_card_opened_again_still_shows_its_last_screen() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        var card = hub.SelectedCard;
        var drawn = new List<object?>();
        hub.DrawDetailFrame = drawn.Add;
        hub.CloseDetail();
        Settle(window);
        drawn.Clear();

        hub.SelectCard(card);
        Settle(window);

        Assert.Equal((true, 1), (Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible, _connector.Connected.Count));
        Assert.NotNull(Assert.Single(drawn));
    });

    [Fact]
    public Task A_card_whose_agent_ended_before_the_app_opened_offers_resume() => OnRail(
        Over,
        "rail-ended-empty",
        static (_, panel, _) =>
        {
            Assert.True(Named<Border>(panel, "DetailRailEmpty").IsEffectivelyVisible);
            Assert.Equal(Labels.RailResume, (string?)Named<Button>(panel, "DetailRailButton").Content);
            return Task.CompletedTask;
        },
        new CardAgentSeatView(State: "ended", Resumable: true));

    [Fact]
    public Task A_running_agent_that_only_the_seat_names_shows_its_terminal() => OnRail(
        Over,
        frame: null,
        async (_, panel, window) =>
        {
            await Until(window, () => _connector.Connected.Count == 1);

            Assert.False(Named<Border>(panel, "DetailRailEmpty").IsEffectivelyVisible);
        },
        new CardAgentSeatView(State: "working", Session: Session));

    [Fact]
    public Task A_card_whose_session_turns_out_ended_gives_resume_the_keys() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);

        Assert.True(Named<Button>(panel, "DetailRailResume").IsFocused);
    });

    [Fact]
    public Task An_ended_card_has_resume_as_its_one_action() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        var card = hub.SelectedCard!;

        Assert.Equal((Labels.RailResume, "Ended", "Ended"), (card.PrimaryQuickActionLabel, card.StatusWord, card.DetailAgentStatus));
        Assert.DoesNotContain(hub.SidebarAgents, a => string.Equals(a.CardId, card.Id, StringComparison.Ordinal));
        await card.RunPrimaryQuickActionAsync(Token);
        _ = Assert.Single(_server.Woken);
    });

    [Fact]
    public Task An_ended_card_that_the_server_still_calls_idle_says_ended() => OnRail(
        Running with { Status = new CardStatusView("Idle", "quiet", "Idle") },
        frame: null,
        async (hub, _, window) =>
        {
            await Until(window, () => hub.DetailTerminal.Rows.Count > 0);
            hub.DetailTerminal.SessionEnded();
            Settle(window);

            Assert.Equal(("Ended", "Ended"), (hub.SelectedCard!.CardLine, hub.SelectedCard.StatusWord));
        });

    [Fact]
    public Task Opening_another_card_moves_the_keys_to_its_start() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        _server.SeedBoards(BoardSamples.Board([Over, BoardSamples.Card("crd_2", "To Do", "Fix the date picker")], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        _server.CardReplies = new CardReplyDetailView();

        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_2", StringComparison.Ordinal)));
        await hub.LoadReplies(Token);
        Settle(window);
        await Until(window, () => Named<Button>(panel, "DetailRailButton").IsFocused);

        Assert.True(Named<Button>(panel, "DetailRailButton").IsFocused);
    });

    [Fact]
    public Task The_ended_rail_says_when_and_what_on_one_line() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);

        Assert.False(Named<Border>(panel, "Banner").IsEffectivelyVisible);
        Assert.StartsWith("Ended ", hub.RailBarText, StringComparison.Ordinal);
        Assert.EndsWith(Labels.RailResumeBody, hub.RailBarText, StringComparison.Ordinal);
    });

    [Fact]
    public Task A_card_without_an_agent_has_one_start_in_the_rail() => OnRail(Fresh, frame: null, static (_, panel, _) =>
    {
        Assert.True(Named<Button>(panel, "DetailRailButton").IsEffectivelyVisible);
        Assert.False(Named<Button>(panel, "DetailQuickActionButton").IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_refusal_stands_once_while_the_card_is_open() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-009", ErrorKind.Unavailable, "Claude Code is not signed in"));

        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => hub.SelectedCard!.HasNote);

        Assert.False(hub.SelectedCard!.ShowsNoteOnBoard);
        var card = hub.SelectedCard;
        hub.CloseDetail();
        Assert.Equal(card.HasNote, card.ShowsNoteOnBoard);
    });

    [Fact]
    public Task The_seats_session_wins_over_the_one_the_card_lists() => OnRail(
        Running,
        frame: null,
        async (_, _, window) =>
        {
            await Until(window, () => _connector.Connected.Any(static c => c.Contains("snd-new", StringComparison.Ordinal)));

            Assert.Contains("snd-new", _connector.Connected[^1], StringComparison.Ordinal);
        },
        new CardAgentSeatView(State: "working", Session: "claude-code/snd-new"));

    [Theory]
    [InlineData(null)]
    [InlineData("blk_old")]
    public Task Open_in_Rex_and_Peek_take_the_agent_the_seat_runs(string? block) => OnRail(
        block is null ? Running : BoardSamples.Card("crd_1", "In Progress", "Plan the route", sessions: 1, rexBlocks: [block]),
        frame: null,
        async (hub, _, window) =>
        {
            await Until(window, () => _connector.Connected.Any(static c => c.Contains("snd-new", StringComparison.Ordinal)));
            var card = hub.SelectedCard!;

            await card.OpenInRex(Token);
            hub.OpenPeek(card);

            Assert.Equal("focus-session claude-code/snd-new", Assert.Single(_server.BoardCallLog, static c => c.StartsWith("focus", StringComparison.Ordinal)));
            Assert.Equal("claude-code/snd-new", hub.PeekTerminal.Target?.Key);
        },
        new CardAgentSeatView(State: "working", Session: "claude-code/snd-new"));

    [Fact]
    public Task A_started_agent_that_is_not_there_yet_is_dialled_again() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        NotThereYet();
        Answer("started", Session);

        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => _connector.Connected.Count == 1);
        Settle(window);

        Assert.Equal((false, Labels.BoardTerminalNotConnected), (Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible, hub.DetailChatStatusText));
        FrameFile.Save(window, "rail-not-there-yet");
        There();
        await Until(
            window,
            () =>
            {
                hub.DetailTerminal.Tick();
                return hub.DetailTerminal.State == TerminalState.Attached;
            });
        Assert.Equal(2, _connector.Connected.Count);
    });

    [Fact]
    public Task An_agent_that_never_appears_says_so_and_offers_to_try_again() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        hub.RailPatience = TimeSpan.Zero;
        NotThereYet();
        Answer("started", Session);

        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible);

        FrameFile.Save(window, "rail-never-appeared");
        var button = Named<Button>(panel, "DetailRailResume");
        Assert.Equal((Labels.RailTryAgain, Labels.RailNoTerminal), ((string?)button.Content, hub.RailBarText));
        There();
        Press(button);
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached);
        _ = Assert.Single(_server.Woken);
    });

    [Fact]
    public Task A_resume_answer_leaves_the_keys_and_the_tab_where_the_person_put_them() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        var held = new TaskCompletionSource<Result<CardWakeResult>>();
        _server.Wake = _ => held.Task;
        Press(Named<Button>(panel, "DetailRailResume"));
        hub.ShowDetailPropertiesTab();
        Settle(window);
        var notes = Named<TextBox>(panel, "DetailNotesBox");
        _ = notes.Focus();

        held.SetResult(new CardWakeResult(_server.Woken[0].RequestId, "resumed", Session: "claude-code/snd-2"));
        await Until(window, () => _connector.Connected.Count == 2);
        Settle(window);

        Assert.Equal((true, true), (hub.ShowDetailProperties, notes.IsFocused));
    });

    [Fact]
    public Task A_lost_conversation_offers_start_and_says_so() => OnRail(
        Over,
        "rail-lost-conversation",
        static (hub, panel, _) =>
        {
            var button = Named<Button>(panel, "DetailRailButton");

            Assert.Equal((Labels.RailStart, Labels.RailLostBody), ((string?)button.Content, hub.RailBody));
            Assert.Equal(Labels.RailStart, hub.SelectedCard!.PrimaryQuickActionLabel);
            return Task.CompletedTask;
        },
        new CardAgentSeatView(State: "ended", Resumable: false));

    [Fact]
    public Task The_started_line_goes_when_that_agent_ends() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        Answer("started", Session);
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached);

        _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = new CardAgentSeatView(State: "ended", Resumable: true, Session: Session) };
        hub.DetailTerminal.SessionEnded();

        await Until(window, () => !hub.SelectedCard!.HasStartLine);
    });

    private void NotThereYet() => (_connector.Script, _connector.EndsWith, _connector.StaysOpen) = ([], 4016, false);

    private void There() => (_connector.Script, _connector.EndsWith, _connector.StaysOpen) = ([Ready, Screen], null, true);

    [Fact]
    public Task A_column_cards_start_starts_its_agent_and_opens_its_terminal() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        var card = hub.SelectedCard!;
        hub.CloseDetail();
        Settle(window);
        Answer("started", Session);
        Assert.Equal(Labels.RailStart, card.PrimaryQuickActionLabel);

        await card.RunPrimaryQuickActionAsync(Token);
        await Until(window, () => _connector.Connected.Count == 1);
        await hub.PressRail(Token);

        Assert.Same(card, hub.SelectedCard);
        Assert.True(hub.ShowDetailChat);
        Assert.Equal("To Do", card.Column);
        _ = Assert.Single(_server.Woken);
    });

    [Fact]
    public Task The_ended_rail_has_one_resume_and_none_in_its_header() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);

        Assert.False(Named<Button>(panel, "DetailQuickActionButton").IsEffectivelyVisible);
        Assert.Equal(Labels.RailResume, hub.SelectedCard!.PrimaryQuickActionLabel);
    });

    [Fact]
    public Task A_start_in_the_reply_history_draws_no_blank_line() => OnRail(Over, frame: null, async (hub, _, _) =>
    {
        _server.CardReplies = new CardReplyDetailView(Replies: [new CardReplyRowView("human:owner", string.Empty, BoardSamples.Noon, "r1")]);
        await hub.LoadReplies(Token);

        Assert.Equal((false, string.Empty), (hub.HasReplyHistory, hub.ReplyHistoryText));
    });

    [Fact]
    public Task The_empty_terminal_offers_the_agents_and_sends_the_picked_one() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        _server.CardReplies = FakeSindriApi.NoAgentRead with
        {
            Agent = new CardAgentSeatView(Occupant: "none", State: "none", Route: "wake", Choices:
                [new("antigravity", "Antigravity", Missing: "not installed"), new("claude-code", "Claude Code", Picked: true), new("codex", "Codex")]),
        };
        await hub.LoadReplies(Token);
        await Until(window, () => Named<ComboBox>(panel, "DetailRailAgent").IsEffectivelyVisible);

        Named<ComboBox>(panel, "DetailRailAgent").SelectedItem = hub.RailAgents[2];
        await Until(window, () => Named<TextBlock>(panel, "DetailRailAgentNote").IsEffectivelyVisible);
        FrameFile.Save(window, "rail-agent-codex");
        Named<ComboBox>(panel, "DetailRailAgent").IsDropDownOpen = true;
        await Until(window, () => Named<ComboBox>(panel, "DetailRailAgent").IsDropDownOpen);
        var missing = Named<ComboBox>(panel, "DetailRailAgent").ContainerFromIndex(0)!;
        Assert.False(missing.IsEffectivelyEnabled);
        FrameFile.Save(window, "rail-agent-list");
        window.RequestedThemeVariant = ThemeVariant.Light;
        Settle(window);
        FrameFile.Save(window, "rail-agent-list-light");
        Named<ComboBox>(panel, "DetailRailAgent").IsDropDownOpen = false;
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal("codex", _server.Woken[0].Provider);
    });

    [Fact]
    public Task A_card_without_a_repo_offers_the_repo() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        _server.SetupAnswer = SetupWithRepos("trailhead", "basecamp");
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-017", ErrorKind.Conflict, "The card has no repository"));

        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => Named<ComboBox>(panel, "DetailRailRepo").IsEffectivelyVisible);
        FrameFile.Save(window, "rail-refused-repo");
        Named<ComboBox>(panel, "DetailRailRepo").SelectedItem = "basecamp";
        _server.Wake = null;
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => _server.Woken.Count == 2);

        Assert.Equal("basecamp", _server.Woken[1].Repo);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_terminal_that_comes_late_takes_typing(bool byTryAgain) => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        hub.RailPatience = byTryAgain ? TimeSpan.Zero : hub.RailPatience;
        await StartLate(panel, window);
        There();
        if (byTryAgain)
        {
            Press(Named<Button>(panel, "DetailRailResume"));
        }

        await Until(window, () => Ticked(hub) == TerminalState.Attached);
        await Until(window, () => panel.ChatTerminal.IsKeyboardFocusWithin);
        window.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.None);
        window.KeyTextInput("q");

        await Until(window, () => _connector.Sent.Any(static m => m.Contains("\"q\"", StringComparison.Ordinal)));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_closed_card_stops_saying_ended_once_an_agent_runs_again(bool newSession) => OnRail(Running, frame: null, async (hub, _, window) =>
    {
        await EndAgent(hub, window);
        var card = hub.SelectedCard!;
        hub.CloseDetail();
        _server.SeedBoards(BoardSamples.Board([newSession ? Running with { Sessions = ["claude-code/snd-2"] } : Running with { WorkingSessions = 1 }], [], leftBehind: 0, BoardSamples.Github));

        await hub.Refresh(_url, Token);
        Settle(window);

        Assert.Equal((false, false), (card.AgentEnded, string.Equals(card.StatusWord, "Ended", StringComparison.Ordinal)));
        Assert.NotEqual(Labels.RailResume, card.PrimaryQuickActionLabel, StringComparer.Ordinal);
        Assert.Contains(hub.SidebarAgents, a => string.Equals(a.CardId, card.Id, StringComparison.Ordinal));
    });

    [Fact]
    public Task A_closed_card_that_is_only_redrawn_still_says_ended() => OnRail(Running, frame: null, async (hub, _, window) =>
    {
        await EndAgent(hub, window);
        var card = hub.SelectedCard!;
        hub.CloseDetail();
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Plan the whole route")], [], leftBehind: 0, BoardSamples.Github));

        await hub.Refresh(_url, Token);
        Settle(window);

        Assert.Equal(("Plan the whole route", true), (card.Title, card.AgentEnded));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_start_that_failed_offers_start_again(bool afterPatience) => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        hub.RailPatience = afterPatience ? TimeSpan.Zero : hub.RailPatience;
        await StartLate(panel, window);
        _server.CardReplies = new CardReplyDetailView(Agent: new CardAgentSeatView(State: "none"));

        await hub.LoadReplies(Token);
        Settle(window);

        var start = Named<Button>(panel, "DetailRailButton");
        Assert.Equal((true, Labels.RailStart, false), (start.IsEffectivelyVisible, (string?)start.Content, Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible));
        Assert.False(hub.SelectedCard!.HasStartLine);
        Press(start);
        await Until(window, () => _server.Woken.Count == 2);
        Assert.NotEqual(_server.Woken[0].RequestId, _server.Woken[1].RequestId, StringComparer.Ordinal);
    });

    [Fact]
    public Task A_resume_that_failed_offers_resume_again() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        NotThereYet();
        Answer("resumed", "claude-code/snd-2");
        Press(Named<Button>(panel, "DetailRailResume"));
        await Until(window, () => _connector.Connected.Count == 2);
        Settle(window);
        _server.CardReplies = new CardReplyDetailView(Agent: new CardAgentSeatView(State: "ended", Resumable: true, Session: "claude-code/ses_0"));
        await hub.LoadReplies(Token);
        Settle(window);
        Assert.Equal(Labels.BoardTerminalNotConnected, hub.DetailChatStatusText);   // not before the first new dial

        hub.DetailTerminal.RetryNow();
        await Until(window, () => Named<Border>(panel, "DetailRailEmpty").IsEffectivelyVisible);
        Settle(window);

        Assert.Equal(Labels.RailResume, (string?)Named<Button>(panel, "DetailRailButton").Content);
    });

    [Fact]
    public Task A_read_from_before_the_press_does_not_end_the_wait() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        var held = new TaskCompletionSource<Result<CardReplyDetailView>>();
        _server.ReadReplies = _ => held.Task;
        var old = hub.LoadReplies(Token);
        _server.ReadReplies = null;
        await StartLate(panel, window);

        held.SetResult(new CardReplyDetailView(Agent: new CardAgentSeatView(State: "none")));
        await old;
        Settle(window);

        Assert.Equal((false, Labels.BoardTerminalNotConnected), (Named<Border>(panel, "DetailRailEmpty").IsEffectivelyVisible, hub.DetailChatStatusText));
    });

    [Fact]
    public Task Two_starts_whose_answers_cross_are_both_waited_for() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        _server.SeedBoards(BoardSamples.Board([Fresh, BoardSamples.Card("crd_2", "To Do", "Fix the date picker")], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        var answers = new Dictionary<string, TaskCompletionSource<Result<CardWakeResult>>>(StringComparer.Ordinal) { ["crd_1"] = new(), ["crd_2"] = new() };
        _server.Wake = body => answers[body.Card].Task;
        _server.ReadReplies = static card => Task.FromResult<Result<CardReplyDetailView>>(Starting(string.Equals(card, "crd_1", StringComparison.Ordinal) ? "claude-code/snd-a" : "claude-code/snd-b"));
        NotThereYet();
        var cards = hub.Columns.SelectMany(static c => c.Cards).OrderBy(static c => c.Id, StringComparer.Ordinal).ToList();
        var first = cards[0].RunPrimaryQuickActionAsync(Token);
        var second = cards[1].RunPrimaryQuickActionAsync(Token);

        answers["crd_2"].SetResult(new CardWakeResult(_server.Woken[1].RequestId, "started", Session: "claude-code/snd-b"));
        await second;
        answers["crd_1"].SetResult(new CardWakeResult(_server.Woken[0].RequestId, "started", Session: "claude-code/snd-a"));
        await first;

        foreach (var (card, session) in new[] { (cards[1], "snd-b"), (cards[0], "snd-a") })
        {
            hub.SelectCard(card);
            var dialled = _connector.Connected.Count;
            hub.DetailTerminal.RetryNow();
            await Until(window, () => _connector.Connected.Count > dialled && hub.DetailTerminal.State == TerminalState.Starting);

            Assert.Contains(session, _connector.Connected[^1], StringComparison.Ordinal);
            Assert.Equal((TerminalState.Starting, false), (hub.DetailTerminal.State, Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible));
        }
    });

    [Fact]
    public Task A_header_menu_without_a_primary_button_says_more() => OnRail(Fresh, frame: null, static (hub, panel, _) =>
    {
        var menu = Named<Button>(panel, "DetailQuickActionMenuButton");

        Assert.Equal((true, "More"), (menu.IsEffectivelyVisible, menu.Content as string));
        Assert.StartsWith("More", Avalonia.Automation.AutomationProperties.GetName(menu)!, StringComparison.Ordinal);
        Assert.NotEmpty(hub.SelectedCard!.QuickActionMenuItems);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_header_menu_beside_a_primary_button_is_an_arrow() => OnRail(Running, frame: null, static (_, panel, _) =>
    {
        Assert.Equal("▾", Named<Button>(panel, "DetailQuickActionMenuButton").Content as string);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("delivered", "An agent already runs on this card. Its terminal is open.")]
    [InlineData("queued", "Waiting for the card's agent.")]
    [InlineData("uncertain", "Sindri can't tell if an agent started. Look at the agent's terminal.")]
    public Task A_start_that_typed_nothing_does_not_speak_of_a_message(string outcome, string words) => OnRail(Fresh, frame: null, async (hub, _, window) =>
    {
        var card = hub.SelectedCard!;
        hub.CloseDetail();
        Settle(window);
        _server.Wake = body =>
        {
            // why: an agent that already runs, or that a message waits for, has the seat; a seat with nobody on it would take the line away
            _server.CardReplies = string.Equals(outcome, "uncertain", StringComparison.Ordinal) ? _server.CardReplies : Starting(Session);
            return Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(body.RequestId, outcome, Session: Session));
        };

        await card.RunPrimaryQuickActionAsync(Token);

        Assert.Equal(words, card.StartResult);
    });

    [Fact]
    public Task A_slow_resume_keeps_saying_that_the_terminal_is_not_connected() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        NotThereYet();
        Answer("resumed", "claude-code/snd-2");
        _server.CardReplies = new CardReplyDetailView(Agent: new CardAgentSeatView(State: "starting", Session: "claude-code/snd-2"));
        Press(Named<Button>(panel, "DetailRailResume"));
        await Until(window, () => _connector.Connected.Count == 2);

        for (var dials = 3; dials <= 5; dials++)
        {
            hub.DetailTerminal.RetryNow();
            await Until(window, () => _connector.Connected.Count == dials);
            await hub.LoadReplies(Token);
            Settle(window);

            Assert.Equal(Labels.BoardTerminalNotConnected, hub.DetailChatStatusText);
            Assert.Equal((false, false), (Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible, Named<Border>(panel, "DetailRailEmpty").IsEffectivelyVisible));
        }

        There();
        hub.DetailTerminal.RetryNow();
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached);
        await Until(window, () => panel.ChatTerminal.IsKeyboardFocusWithin);
        window.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.None);
        window.KeyTextInput("q");

        await Until(window, () => _connector.Sent.Any(static m => m.Contains("\"q\"", StringComparison.Ordinal)));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_seat_that_was_not_read_is_not_called_empty(bool readFails)
    {
        _server.CardRepliesError = readFails ? new Error("SND-BOARD-013", ErrorKind.Unavailable, "the card can't be read") : null;
        return OnRail(Fresh, frame: null, async (hub, panel, window) =>
        {
            if (!readFails)
            {
                _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = null };
                await hub.LoadReplies(Token);
                Settle(window);
            }

            Assert.Equal(
                ("Sindri can't tell if an agent runs on this card", "Start opens its terminal, or the running agent's."),
                (hub.RailTitle, hub.RailBody));
            Assert.True(Named<Button>(panel, "DetailRailButton").IsEffectivelyVisible);
        });
    }

    [Theory]
    [InlineData("none", "Take hands-off away, or restore the card.")]
    [InlineData("ended", "Start the card's workflow.")]
    [InlineData("paused", "Write in the agent's terminal.")]
    [InlineData("none", "")]
    public Task A_refusal_is_the_title_and_leaves_no_button(string state, string fix) => OnRail(Fresh, frame: null, (_, panel, _) =>
    {
        Assert.Equal("The card is hands-off.", Named<TextBlock>(panel, "DetailRailTitle").Text);
        var body = Named<TextBlock>(panel, "DetailRailBody");
        Assert.Equal((fix, fix.Length > 0), (body.Text, body.IsEffectivelyVisible));
        Assert.False(Named<Button>(panel, "DetailRailButton").IsEffectivelyVisible);
        return Task.CompletedTask;
    }, new CardAgentSeatView(State: state, Refusal: new CardSeatRefusalView("SND-WAKE-099", "The card is hands-off.", fix)));

    [Fact]
    public Task A_refusal_under_an_ended_screen_leaves_no_resume() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        _server.CardReplies = FakeSindriApi.NoAgentRead with
        {
            Agent = new CardAgentSeatView(State: "ended", Resumable: true, Refusal: new CardSeatRefusalView("SND-WAKE-099", "No agent of this card runs.", "Start the card's workflow.")),
        };
        await hub.LoadReplies(Token);
        Settle(window);

        Assert.True(Named<Border>(panel, "DetailRailBar").IsEffectivelyVisible);
        Assert.Equal("No agent of this card runs. Start the card's workflow.", hub.RailBarText);
        Assert.False(Named<Button>(panel, "DetailRailResume").IsEffectivelyVisible);
    });

    [Fact]
    public Task An_open_card_shows_an_agent_that_somebody_else_started() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        _server.CardReplies = Seated("working", "claude-code/snd-other");

        await hub.Refresh(_url, Token);   // the board reads the same as before

        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached);
        Assert.False(Named<Border>(panel, "DetailRailEmpty").IsEffectivelyVisible);
    });

    [Theory]
    [InlineData("claude-code/snd-1")]   // the conversation before this one: the rail gives the start up
    [InlineData("claude-code/snd-2")]   // the new one, too early: the rail ends its terminal
    public Task A_resume_that_was_read_as_ended_too_early_still_shows_the_agent(string tooEarly)
    {
        var clock = new FakeTimeProvider(BoardSamples.Noon);
        return OnRail(Fresh, clock: clock, body: async (hub, panel, window) =>
        {
            hub.SetShown(shown: true);
            NotThereYet();
            Answer("resumed", "claude-code/snd-2");
            Press(Named<Button>(panel, "DetailRailButton"));
            await Until(window, () => _connector.Connected.Count == 1 && hub.DetailTerminal.State == TerminalState.Starting);
            _server.CardReplies = Seated("ended", tooEarly);
            hub.DetailTerminal.RetryNow();
            await Until(window, () => hub.DetailTerminal.Target is null || hub.DetailTerminal.State == TerminalState.Ended);

            There();
            _server.CardReplies = Seated("working", "claude-code/snd-2");
            clock.Advance(BoardHubViewModel.SessionReadEvery);

            await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached);
            await Until(window, () => panel.ChatTerminal.IsKeyboardFocusWithin);
        });
    }

    [Fact]
    public Task An_ended_screen_beats_a_seat_that_still_says_idle() => OnRail(Running, frame: null, async (hub, _, window) =>
    {
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached);
        _server.CardReplies = Seated("idle", Session);
        await hub.LoadReplies(Token);

        hub.DetailTerminal.SessionEnded();
        Settle(window);
        await Task.Delay(50, Token);
        Settle(window);

        var card = hub.SelectedCard!;
        Assert.Equal((true, "Ended"), (card.AgentEnded, card.StatusWord));
    });

    [Fact]
    public Task A_resumed_agents_terminal_takes_the_start_line_away() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        Answer("resumed", "claude-code/snd-2");
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached && !hub.SelectedCard!.IsStarting);

        Assert.False(Named<TextBlock>(panel, "DetailStartLine").IsEffectivelyVisible);
    });

    [Fact]
    public Task A_start_in_flight_says_starting_once() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        var held = new TaskCompletionSource<Result<CardWakeResult>>();
        _server.Wake = _ => held.Task;
        NotThereYet();
        Press(Named<Button>(panel, "DetailRailButton"));
        _server.CardReplies = Seated("starting", "claude-code/snd-2");
        await hub.LoadReplies(Token);
        Settle(window);

        Assert.Equal(Labels.BoardStartingAgent, hub.SelectedCard!.StartLine);
        Assert.Equal(string.Empty, hub.DetailChatStatusText);

        held.SetResult(new CardWakeResult("r", "started", "claude-code/snd-2"));
        await Until(window, () => !hub.SelectedCard!.IsStarting);
        Assert.Equal(Labels.BoardTerminalNotConnected, Named<TextBlock>(panel, "DetailChatStatus").Text);
        Assert.False(string.Equals(hub.SelectedCard!.StartLine, Labels.BoardStartingAgent, StringComparison.Ordinal));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_header_stops_saying_starting_once_the_wake_answered(bool resume) => OnRail(resume ? Running : Fresh, frame: null, async (hub, panel, window) =>
    {
        var button = "DetailRailButton";
        if (resume)
        {
            await EndAgent(hub, window);
            button = "DetailRailResume";
        }

        var wake = new TaskCompletionSource<Result<CardWakeResult>>();
        var board = new TaskCompletionSource();
        _server.Wake = _ => wake.Task;
        (_connector.Script, _connector.StaysOpen) = ([], true);   // the terminal is not attached yet
        var read = _server.BoardCallLog.Last(static c => c.StartsWith("get ", StringComparison.Ordinal));
        Press(Named<Button>(panel, button));
        _server.HoldBoardCall(read, board.Task);
        wake.SetResult(new CardWakeResult("r", resume ? "resumed" : "started", Session: "claude-code/snd-2"));
        await Until(window, () => hub.DetailTerminal.Target is not null && !hub.SelectedCard!.IsStarting);
        Settle(window);

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, Labels.BoardStartingAgent, StringComparison.Ordinal));
        Assert.Equal(Labels.BoardTerminalNotConnected, Named<TextBlock>(panel, "DetailChatStatus").Text);
        board.SetResult();
    });

    [Fact]
    public Task The_terminal_has_no_focus_border_until_it_is_attached() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        (_connector.Script, _connector.StaysOpen) = ([], true);   // the socket opens and says nothing yet
        Answer("started", Session);
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => _connector.Connected.Count == 1 && panel.ChatTerminal.IsKeyboardFocusWithin);
        Settle(window);
        Assert.Equal(TerminalState.Connecting, hub.DetailTerminal.State);
        var frame = panel.ChatTerminal.GetVisualDescendants().OfType<Border>().First(static b => b.Classes.Contains("frame"));
        var waiting = frame.BorderBrush;

        _ = Named<Button>(panel, "DetailChatTabButton").Focus(NavigationMethod.Tab);
        Settle(window);

        Assert.False(panel.ChatTerminal.IsKeyboardFocusWithin);
        Assert.Equal(frame.BorderBrush, waiting);
    });

    [Theory]
    [InlineData(4001)]
    [InlineData(4015)]
    [InlineData(1008)]
    public Task A_terminal_that_will_not_connect_stops_saying_not_connected_yet(int code) => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        (_connector.Script, _connector.StaysOpen, _connector.EndsWith) = ([], false, code);
        Answer("started", Session);
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => _connector.Connected.Count == 1 && !hub.SelectedCard!.IsStarting && hub.DetailTerminal.State != TerminalState.Connecting);
        Settle(window);

        Assert.NotEqual(Labels.BoardTerminalNotConnected, hub.DetailChatStatusText, StringComparer.Ordinal);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_redial_after_a_dropped_connection_says_that_it_reconnects(bool attached) => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        (_connector.Script, _connector.StaysOpen) = (attached ? [Ready, Screen] : [], true);
        Answer("started", Session);
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => _connector.Connected.Count == 1 && !hub.SelectedCard!.IsStarting && (!attached || hub.DetailTerminal.State == TerminalState.Attached));

        _connector.Script = [];
        hub.DetailTerminal.SocketDropped();
        hub.DetailTerminal.RetryNow();
        await Until(window, () => _connector.Connected.Count == 2);
        Settle(window);

        Assert.Equal((TerminalState.Connecting, "Reconnecting agent session\u2026"), (hub.DetailTerminal.State, hub.DetailChatStatusText));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Start_and_Resume_stay_disabled_while_a_press_would_be_ignored(bool resume) => OnRail(resume ? Running : Fresh, frame: null, async (hub, panel, window) =>
    {
        var name = "DetailRailButton";
        if (resume)
        {
            await EndAgent(hub, window);
            name = "DetailRailResume";
        }

        var wake = new TaskCompletionSource<Result<CardWakeResult>>();
        var board = new TaskCompletionSource();
        _server.Wake = _ => wake.Task;
        var read = _server.BoardCallLog.Last(static c => c.StartsWith("get ", StringComparison.Ordinal));
        var button = Named<Button>(panel, name);
        Press(button);
        _server.HoldBoardCall(read, board.Task);
        wake.SetResult(new CardWakeResult("r", "cancelled"));
        await Until(window, () => !hub.SelectedCard!.IsStarting);
        Settle(window);

        var card = hub.SelectedCard!;
        Assert.Equal((true, false), (button.IsEffectivelyVisible, button.IsEffectivelyEnabled));
        Assert.False(card.PrimaryQuickAction?.Kind == BoardCardQuickActionKind.Wake && card.CanRunPrimaryQuickAction);

        board.SetResult();
        await Until(window, () => button.IsEffectivelyEnabled);
        Press(button);
        await Until(window, () => _server.Woken.Count == 2);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_focused_terminal_has_no_ring_round_its_frame(bool attached) => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        (_connector.Script, _connector.StaysOpen) = (attached ? [Ready, Screen] : [], true);
        Answer("started", Session);
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => _connector.Connected.Count == 1 && !hub.SelectedCard!.IsStarting && (!attached || hub.DetailTerminal.State == TerminalState.Attached));
        var tab = Named<Button>(panel, "DetailChatTabButton");
        _ = tab.Focus(NavigationMethod.Tab);
        Settle(window);
        _ = Assert.Single(Rings(tab));   // other controls keep their ring
        var frame = panel.ChatTerminal.GetVisualDescendants().OfType<Border>().First(static b => b.Classes.Contains("frame"));
        var away = frame.BorderBrush;

        _ = panel.ChatTerminal.Focus(NavigationMethod.Tab);
        Settle(window);

        Assert.True(panel.ChatTerminal.IsFocused);
        Assert.Empty(Rings(panel.ChatTerminal));
        Assert.Equal(attached, !Equals(frame.BorderBrush, away));
    });

    private static IEnumerable<Control> Rings(Control control) =>
        AdornerLayer.GetAdornerLayer(control)!.Children.Where(c => ReferenceEquals(AdornerLayer.GetAdornedElement(c), control));

    [Fact]
    public Task An_ended_agent_has_Resume_and_no_reply_box() => OnRail(Running, frame: null, async (hub, _, window) =>
    {
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached);
        _server.CardReplies = Seated("idle", Session) with { Reply = new CardReplyStateView("ready") };
        await hub.LoadReplies(Token);

        hub.DetailTerminal.SessionEnded();
        Settle(window);

        Assert.Equal((true, false), (hub.ShowRailBar, hub.ShowReply));
    });

    [Theory]
    [InlineData(true)]    // the card is open when somebody else starts the agent, and the board lists its session at once
    [InlineData(false)]   // the card is opened while the agent starts
    public async Task A_starting_agent_that_the_card_already_lists_never_stays_ended(bool openBefore)
    {
        NotThereYet();
        await OnRail(openBefore ? Fresh : Running, frame: null, seat: openBefore ? null : Seated("starting", Session).Agent, body: async (hub, _, window) =>
        {
            if (openBefore)
            {
                _server.CardReplies = Seated("starting", Session);
                _server.SeedBoards(BoardSamples.Board([Running], [], leftBehind: 0, BoardSamples.Github));
                await hub.Refresh(_url, Token);
            }

            await Until(window, () => _connector.Connected.Count >= 1 && hub.DetailTerminal.State == TerminalState.Starting);
            var dials = _connector.Connected.Count;
            await hub.LoadReplies(Token);   // another read of the same wait opens nothing again
            Settle(window);
            Assert.Equal((dials, TerminalState.Starting), (_connector.Connected.Count, hub.DetailTerminal.State));

            There();
            hub.DetailTerminal.RetryNow();

            await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached);
            Assert.False(hub.SelectedCard!.AgentEnded);
        });
    }

    [Fact]
    public async Task A_slow_older_read_does_not_overwrite_a_newer_one() => await OnRail(Fresh, frame: null, async (hub, _, window) =>
    {
        var older = new TaskCompletionSource<Result<CardReplyDetailView>>();
        _server.ReadReplies = _ => older.Task;
        var first = hub.LoadReplies(Token);
        _server.ReadReplies = null;
        _server.CardReplies = Asking("Which way now?");
        await hub.LoadReplies(Token);

        older.SetResult(Asking("Which way before?"));
        await first;
        Settle(window);

        Assert.Equal("Which way now?", hub.ReplyQuestionText);
    });

    [Fact]
    public async Task A_choice_keeps_the_focus_through_two_equal_reads() => await OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        _server.CardReplies = Asking("Which way?");
        await hub.LoadReplies(Token);
        Settle(window);
        var choice = Buttons(panel, "north").Single();
        _ = choice.Focus(NavigationMethod.Tab);

        _server.CardReplies = Asking("Which way?");
        await hub.LoadReplies(Token);
        await hub.LoadReplies(Token);
        Settle(window);

        Assert.True(choice.IsFocused);
    });

    [Theory]
    [InlineData(true)]    // the seat names the session by then
    [InlineData(false)]   // the seat is not read yet
    public Task A_new_name_for_the_same_agent_opens_no_second_terminal(bool seatRead) => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        Answer("started", "claude-code/snd-2");
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached && !hub.SelectedCard!.IsStarting);
        _server.CardReplies = seatRead ? Seated("working", "claude-code/snd-2") : FakeSindriApi.NoAgentRead;
        await hub.LoadReplies(Token);

        _server.SeedBoards(BoardSamples.Board([Running], [], leftBehind: 0, BoardSamples.Github));   // the scan's own name for it
        await hub.Refresh(_url, Token);
        await hub.LoadReplies(Token);
        await hub.LoadReplies(Token);
        Settle(window);

        _ = Assert.Single(_connector.Connected);
        Assert.Equal(TerminalState.Attached, hub.DetailTerminal.State);
    });

    [Fact]
    public Task Another_session_on_the_seat_still_moves_the_rail() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        Answer("started", "claude-code/snd-2");
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached && !hub.SelectedCard!.IsStarting);
        _server.CardReplies = Seated("working", "claude-code/snd-3");
        await hub.LoadReplies(Token);

        await Until(window, () => hub.DetailTerminal.Target?.Key == "claude-code/snd-3");
    });

    [Fact]
    public async Task The_same_choices_under_a_new_question_are_new_buttons() => await OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        _server.CardReplies = Asking("Keep the branch?");
        await hub.LoadReplies(Token);
        Settle(window);
        var choice = Buttons(panel, "north").Single();
        _ = choice.Focus(NavigationMethod.Tab);

        _server.CardReplies = Asking("Delete the branch?");
        await hub.LoadReplies(Token);
        Settle(window);

        Assert.False(choice.IsFocused);
        Assert.NotSame(choice, Buttons(panel, "north").Single());
    });

    [Fact]
    public Task A_started_agent_that_is_not_there_yet_shows_one_line() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        NotThereYet();
        Answer("started", "claude-code/snd-2");
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Starting && !hub.SelectedCard!.IsStarting);
        Settle(window);

        Assert.Equal(Labels.BoardTerminalNotConnected, hub.DetailChatStatusText);
        Assert.False(Named<TextBlock>(panel, "DetailStartLine").IsEffectivelyVisible);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]    // the card is closed and opened again after the other one is all that is left
    public Task An_ended_agent_gives_way_to_another_one_on_the_card(bool reopen) => OnRail(Running, frame: null, async (hub, _, window) =>
    {
        await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached);
        _server.SeedBoards(BoardSamples.Board([Running with { Sessions = ["ses_b", Session] }], [], leftBehind: 0, BoardSamples.Github));   // a second agent, listed first
        await hub.Refresh(_url, Token);
        await Until(window, () => string.Equals(hub.DetailTerminal.Target?.Key, Session, StringComparison.Ordinal));

        hub.DetailTerminal.SessionEnded();
        if (reopen)
        {
            hub.CloseDetail();
        }

        _server.SeedBoards(BoardSamples.Board([Running with { Sessions = ["ses_b"] }], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        if (reopen)
        {
            hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
        }

        await Until(window, () => string.Equals(hub.DetailTerminal.Target?.Key, "ses_b", StringComparison.Ordinal));
    });

    private static CardReplyDetailView Asking(string question) =>
        FakeSindriApi.NoAgentRead with { Reply = new CardReplyStateView("ready", Route: "question", Question: question, Choices: ["north", "south"]) };

    private static CardReplyDetailView Seated(string state, string session) =>
        FakeSindriApi.NoAgentRead with { Agent = new CardAgentSeatView(Occupant: "mate", State: state, Route: "wake", Resumable: true, Session: session) };

    private static TerminalState Ticked(BoardHubViewModel hub)
    {
        hub.DetailTerminal.Tick();
        return hub.DetailTerminal.State;
    }

    // a Start whose terminal isn't there at the first dial
    private async Task StartLate(BoardCardDetailPanel panel, Window window)
    {
        NotThereYet();
        Answer("started", Session);
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => _connector.Connected.Count == 1);
        Settle(window);
    }

    private void Answer(string outcome, string session) => _server.Wake = body =>
    {
        if (string.Equals(outcome, "started", StringComparison.Ordinal) || string.Equals(outcome, "resumed", StringComparison.Ordinal))
        {
            _server.CardReplies = Starting(session);
        }

        return Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(body.RequestId, outcome, Session: session));
    };

    // what Sindri reads from the press until the agent runs
    private static CardReplyDetailView Starting(string session) =>
        FakeSindriApi.NoAgentRead with { Agent = new CardAgentSeatView(Occupant: "mate", State: "starting", Route: "wake", Session: session) };

    internal static RouteAnswer SetupWithRepos(params string[] repos) => new(
        HttpStatusCode.OK,
        Encoding.UTF8.GetString(AwJson.Serialize(
            new SetupView([new SetupStepView("repo", "Add your repo", "done", "Added.", Detail: null, Error: null, Action: null, Progress: null, [.. repos.Select(static r => new SetupItemView(r, "done", Detail: null))])]),
            SindriApiClient.Json)));

    private async Task EndAgent(BoardHubViewModel hub, Window window)
    {
        await Until(window, () => hub.DetailTerminal.Rows.Count > 0);
        _server.SeedBoards(BoardSamples.Board([Over], [], leftBehind: 0, BoardSamples.Github));
        _server.CardReplies = new CardReplyDetailView(Agent: new CardAgentSeatView(State: "ended", Resumable: true));
        hub.DetailTerminal.SessionEnded();
        await hub.Refresh(_url, Token);
        await hub.LoadReplies(Token);
        Settle(window);
    }

    private Task OnRail(BoardCardView card, TimeProvider clock, Func<BoardHubViewModel, BoardCardDetailPanel, Window, Task> body) => OnRail(card, frame: null, body: body, seat: null, clock: clock);

    private async Task OnRail(BoardCardView card, string? frame, Func<BoardHubViewModel, BoardCardDetailPanel, Window, Task> body, CardAgentSeatView? seat = null, TimeProvider? clock = null) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardRailTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github));
            _server.CardReplies = seat is null ? FakeSindriApi.NoAgentRead : FakeSindriApi.NoAgentRead with { Agent = seat };
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), _connector, clock);
            await hub.Refresh(_url, Token);
            var panel = new BoardCardDetailPanel { DataContext = hub };
            var window = new Window { Content = panel, Width = 520, Height = 720 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                await hub.LoadReplies(Token);
                await Task.Delay(50, Token);
                Settle(window);
                if (frame is not null)
                {
                    FrameFile.Save(window, frame);
                }

                await body(hub, panel, window);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    // A socket that closes by itself is read on the pool: the wait also ends only when the terminal has heard of the close.
    private async Task Until(Window window, Func<bool> done)
    {
        bool Settled() => done() && (_connector.StaysOpen || _connector.Live == 0);
        for (var tries = 0; tries < 100 && !Settled(); tries++)
        {
            await Task.Delay(20, Token);
            Settle(window);
        }

        Settle(window);
        Assert.True(Settled());
    }

    private static void Press(Button button) => button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    private static IEnumerable<Button> Buttons(Control root, string words) =>
        root.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, words, StringComparison.Ordinal));

    private static T Named<T>(Control root, string name, string? within = null)
        where T : Control =>
        (within is null ? root : Named<Control>(root, within)).GetVisualDescendants().OfType<T>()
            .Where(c => string.Equals(c.Name, name, StringComparison.Ordinal))
            .OrderByDescending(static c => c.IsEffectivelyVisible).First();

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
