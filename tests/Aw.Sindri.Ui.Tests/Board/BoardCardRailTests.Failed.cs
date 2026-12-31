using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A start or a resume that failed, as the rail says it (<see cref="BoardCardRailTests"/>, continued).</summary>
public sealed partial class BoardCardRailTests
{
    // the seat's last failure says why the last start failed: a press still works
    [Fact]
    public Task A_start_that_failed_says_why_above_a_start_that_stays() => OnRail(Fresh, frame: null, (_, panel, _) =>
    {
        Assert.Equal(
            ("The agent didn't start in time.", "Press Start to try again."),
            (Named<TextBlock>(panel, "DetailRailTitle").Text, Named<TextBlock>(panel, "DetailRailBody").Text));
        Assert.True(Named<Button>(panel, "DetailRailButton").IsEffectivelyVisible);
        return Task.CompletedTask;
    }, Failed("none"));

    [Fact]
    public Task A_resume_that_failed_says_why_beside_a_resume_that_stays() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = Failed("ended") };
        await hub.LoadReplies(Token);
        Settle(window);

        Assert.Equal("The agent didn't start in time. Press Start to try again.", hub.RailBarText);
        Assert.True(Named<Button>(panel, "DetailRailResume").IsEffectivelyVisible);
    });

    [Fact]
    public Task A_press_that_is_refused_now_shows_its_own_reason_only() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-009", ErrorKind.Unavailable, "Claude Code is not signed in"));

        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => hub.SelectedCard!.HasNote);
        Settle(window);

        Assert.False(string.Equals("The agent didn't start in time.", Named<TextBlock>(panel, "DetailRailTitle").Text, StringComparison.Ordinal));
        Assert.DoesNotContain("Press Start to try again.", hub.RailBody, StringComparison.Ordinal);
        Assert.True(Named<Button>(panel, "DetailRailButton").IsEffectivelyVisible);
    }, Failed("none"));

    private const string Lost = "The earlier conversation of the card's agent can't be continued, so a new agent started.";
    private const string NoCheckout = "The agent's checkout could not be made.";

    // the steps of a try by hand: a resume that fails, a start that fails, and one more start
    [Fact]
    public Task A_second_failed_start_shows_its_reason_and_never_says_started() => OnRail(Running, frame: null, async (hub, panel, window) =>
    {
        await EndAgent(hub, window);
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-010", ErrorKind.Conflict, "the conversation is lost"));
        Press(Named<Button>(panel, "DetailRailResume"));
        await Until(window, () => hub.SelectedCard!.HasNote);

        await StartThenFail(hub, window, "claude-code/snd-2");
        Assert.Contains(NoCheckout, Said(panel), StringComparison.Ordinal);

        await StartThenFail(hub, window, "claude-code/snd-3", before: "claude-code/snd-2");

        Assert.Contains(NoCheckout, Said(panel), StringComparison.Ordinal);
        Assert.DoesNotContain("new agent started", Said(panel), StringComparison.Ordinal);
        Assert.DoesNotContain("Agent started", Said(panel), StringComparison.Ordinal);
    });

    [Fact]
    public Task A_failure_that_arrives_after_the_note_of_its_press_shows() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-009", ErrorKind.Unavailable, "Claude Code is not signed in"));
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => hub.SelectedCard!.HasNote);

        await Read(hub, window, Failure("none", "claude-code/snd-2"));

        Assert.Contains(NoCheckout, Said(panel), StringComparison.Ordinal);
        Assert.False(hub.SelectedCard!.HasNote);
    });

    [Fact]
    public Task A_taken_start_says_started_only_once_the_seat_shows_the_agent() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        var card = hub.SelectedCard!;
        NotThereYet();
        TakeStart("claude-code/snd-2");
        _server.CardReplies = Starting("claude-code/snd-2");
        await card.Start(Token);
        Settle(window);
        Assert.DoesNotContain("Agent started", card.StartLine, StringComparison.Ordinal);

        await Read(hub, window, new CardAgentSeatView(State: "working", Route: "wake", Session: "claude-code/snd-2"));

        Assert.Equal("Agent started. " + Lost, card.StartLine);
    });

    [Fact]
    public Task The_note_of_a_press_goes_with_its_card() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        var card = hub.SelectedCard!;
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-009", ErrorKind.Unavailable, "Claude Code is not signed in"));
        Press(Named<Button>(panel, "DetailRailButton"));
        await Until(window, () => card.HasNote);

        hub.CloseDetail();
        Settle(window);

        Assert.False(card.HasNote);
    });

    // the board read drops the failed launch before the seat does, and nothing on the board changes afterwards
    [Fact]
    public Task A_column_card_offers_Start_once_a_start_has_failed() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        NotThereYet();
        _server.CardReplies = Starting("claude-code/snd-2");
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "To Do", "Plan the route", sessions: 1)], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        await hub.LoadReplies(Token);
        Settle(window);
        var card = hub.SelectedCard!;
        _ = Assert.Single(hub.SidebarAgents);

        _server.SeedBoards(BoardSamples.Board([Fresh], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        await Read(hub, window, Failure("none", "claude-code/snd-2"));

        Assert.Equal((Labels.RailStart, false), (card.PrimaryQuickAction?.Label, card.CanPeek));
        Assert.Empty(hub.SidebarAgents);
    });

    [Fact]
    public Task A_card_the_filter_hides_stays_under_live_agents() => OnRail(Running, frame: null, seat: Seated("working", "claude-code/snd-2").Agent, body: async (hub, panel, window) =>
    {
        _server.SeedBoards(BoardSamples.Board([Running, BoardSamples.Card("crd_2", "In Progress", "Fix the date picker", sessions: 1)], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        hub.FilterQuery = "route";
        Settle(window);

        hub.CloseDetail();

        Assert.Equal("crd_1 crd_2", string.Join(' ', hub.SidebarAgents.Select(static a => a.CardId)));
    });

    // the board read dropped the failed launch, and the card is left before the seat says so too
    [Fact]
    public Task A_card_left_after_a_failed_start_leaves_live_agents() => OnRail(Fresh, frame: null, async (hub, panel, window) =>
    {
        NotThereYet();
        _server.CardReplies = Starting("claude-code/snd-2");
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "To Do", "Plan the route", sessions: 1)], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        await hub.LoadReplies(Token);
        Settle(window);
        var card = hub.SelectedCard!;
        _server.SeedBoards(BoardSamples.Board([Fresh], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        _ = Assert.Single(hub.SidebarAgents);

        hub.CloseDetail();
        Settle(window);

        Assert.Equal((Labels.RailStart, false), (card.PrimaryQuickAction?.Label, card.CanPeek));
        Assert.Empty(hub.SidebarAgents);
    });

    private void TakeStart(string session) =>
        _server.Wake = _ => Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(Outcome: "started", Note: Lost, Session: session));

    // the press is taken, and the launch fails after it: the read at the press still holds what was there before
    private async Task StartThenFail(BoardHubViewModel hub, Window window, string session, string? before = null)
    {
        NotThereYet();
        TakeStart(session);
        _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = before is null ? new CardAgentSeatView(State: "ended", Route: "wake") : Failure("ended", before) };
        await hub.SelectedCard!.Start(Token);
        Settle(window);
        await Read(hub, window, Failure("ended", session));
    }

    private async Task Read(BoardHubViewModel hub, Window window, CardAgentSeatView seat)
    {
        _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = seat };
        await hub.LoadReplies(Token);
        Settle(window);
    }

    private static CardAgentSeatView Failure(string state, string session) =>
        new(Occupant: "none", State: state, Route: "wake", LastFailure: new CardSeatRefusalView("SND-LAUNCH-004", NoCheckout, "Check the repository on this computer, then press Start.", session));

    // every line a person reads on the panel
    private static string Said(BoardCardDetailPanel panel) =>
        string.Join('\n', panel.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text));

    private static CardAgentSeatView Failed(string state) =>
        new(Occupant: "none", State: state, Route: "wake", Resumable: string.Equals(state, "ended", StringComparison.Ordinal), LastFailure: new CardSeatRefusalView("SND-LAUNCH-009", "The agent didn't start in time.", "Press Start to try again."));
}
