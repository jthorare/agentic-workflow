using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>GET /sindri/boards/cards/{card}/agent (issue 6030, seam 2): the route is 'wake' only where a wake works.</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task The_seat_of_a_running_agent_routes_to_wake_and_lists_what_waits_oldest_first()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = w.Files.Reporting.Add(_launch);
        var waker = Waker(w);
        _ = await waker.Handle(Wake(First), Token);
        _ = await waker.Handle(Wake(Second, text: "and then this"), Token);

        var working = (await Seat(w)).Value;
        w.EndTurn();
        var idle = (await Seat(w)).Value;

        Assert.Equal(("mate", "working", "wake", _launch.Value, "claude-code"), (working.Occupant, working.State, working.Route, working.Launch, working.Provider));
        Assert.Equal(new[] { (First, Line, "owner"), (Second, "and then this", "owner") }, working.Waiting.Select(static m => (m.Request, m.Text, m.Source)).ToArray());
        Assert.Equal(2, working.Queued);
        Assert.All(working.Waiting, static m => Assert.True(m.At > DateTimeOffset.UnixEpoch));
        Assert.Equal("idle", idle.State);
        Assert.Null(idle.Refusal);
    }

    [Fact]
    public async Task The_seat_of_an_idle_agent_says_since_when_its_own_background_work_runs()
    {
        var w = await World.Start(_home.Path);
        _ = w.Files.Reporting.Add(_launch);
        w.EndTurn();
        var nothing = (await Seat(w)).Value;
        var since = w.Slice.Clock.GetUtcNow();
        w.Files.Wait(_launch, since);

        var waits = (await Seat(w)).Value;
        w.Files.StartTurn(_launch);
        var goesOn = (await Seat(w)).Value;

        // why: 'idle' stays, for the agent still takes a line; the time says that the card is not free
        Assert.Equal(("idle", null), (nothing.State, nothing.BackgroundSince));
        Assert.Equal(("idle", "wake", since), (waits.State, waits.Route, waits.BackgroundSince));
        Assert.Equal(("working", null), (goesOn.State, goesOn.BackgroundSince));
    }

    [Fact]
    public async Task A_card_with_no_running_agent_never_routes_to_wake_before_that_is_built()
    {
        var w = await World.Start(_home.Path);

        var seat = (await Seat(w, live: false)).Value;

        Assert.Equal(("none", "none", "none", "SND-WAKE-099"), (seat.Occupant, seat.State, seat.Route, seat.Refusal!.Code));
        Assert.Empty(seat.Waiting);
    }

    [Fact]
    public async Task A_row_of_the_seat_says_when_Sindri_has_stopped_trying()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, aimed: null, source: "workflow");
        for (var i = 0; i < CardWake.MaxTries; i++)
        {
            _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
            _ = await w.Wakes.Requeue(First, Token);
        }

        await w.Keep(Second, _launch);

        var seat = (await Seat(w)).Value;

        Assert.Equal(new[] { (First, "workflow", true), (Second, "owner", false) }, seat.Waiting.Select(static m => (m.Request, m.Source, m.GivenUp)).ToArray());
    }

    [Fact]
    public async Task An_uncertain_message_closes_the_route_and_the_seat_says_how_to_release_it()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Terminal.Next = CardReplySend.Unknown;
        _ = await Waker(w).Handle(Wake(First), Token);

        var seat = (await Seat(w)).Value;

        Assert.Equal(("none", "SND-WAKE-008"), (seat.Route, seat.Refusal!.Code));
        Assert.Equal(CardWakeSentences.Held(_card, (await w.Wakes.Open(_card, Token)).Value), seat.Refusal);
        Assert.Contains("--release " + First, seat.Refusal.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hands_off_card_has_no_route_and_an_unknown_card_is_not_found()
    {
        var w = await World.Start(_home.Path);
        var row = new BoardCardRow(_card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null, HandsOff: true, Version: 1, KnownInstants.Epoch);

        var seat = (await Seats(w, live: true).Read(new BoardCardDetail(row, [], []), Token)).Value;
        var typo = await new GetCardAgentService(new OneCard(), Seats(w, live: true)).Handle(new GetCardAgentRequest("not a card"), Token);

        Assert.Equal(("none", "SND-BOARD-003"), (seat.Route, seat.Refusal!.Code));
        Assert.True(typo.IsError);
    }

    [Theory]
    [InlineData(TerminalInput.Ended, "The agent has ended, but Sindri has not recorded that yet. Wait a moment, then look at the card again.")]
    [InlineData(TerminalInput.Missing, "The agent has ended, but Sindri has not recorded that yet. Wait a moment, then look at the card again.")]
    [InlineData(TerminalInput.Scrolled, "The agent's terminal is scrolled up in another window. Press q in that window to go back to the live screen.")]
    [InlineData(TerminalInput.Unknown, "Sindri can't read the agent's terminal now. Try again in a moment.")]
    public async Task A_terminal_that_takes_no_line_gives_one_cause_and_what_to_do(TerminalInput now, string says)
    {
        var w = await World.Start(_home.Path);
        w.Terminal.Now = now;

        var seat = (await Seat(w)).Value;

        // why: the card shows the two one after the other, so a second advice would contradict the first
        Assert.Equal(("paused", "SND-WAKE-001", says, string.Empty), (seat.State, seat.Refusal!.Code, seat.Refusal.Detail, seat.Refusal.Fix));
    }

    [Theory]
    [InlineData("tmux -L sindri-launch attach -t =a", "The agent has ended")]
    [InlineData("xdg-open t3://thread", "This agent runs in another app")]
    public void A_missing_session_is_an_ended_agent_only_when_it_ran_in_tmux(string attach, string starts) =>
        Assert.StartsWith(starts, TerminalInputWords.Of(TerminalInput.Missing, attach.Split(' ')), StringComparison.Ordinal);

    private static async Task<Result<CardAgentSeat>> Seat(World w, bool live = true, string? session = null) =>
        await new GetCardAgentService(new OneCard(session), Seats(w, live)).Handle(new GetCardAgentRequest(_card.Value), Token);

    // why: a card with no agent never reaches the run store, the ledger or the event factory
    private static CardSeats Seats(World w, bool live) =>
        new(live ? w.Targets : new CardReplyTargets(new OneLaunch(live: false), null!, null!, null!, w.Terminal, w.Files), w.Wakes, new OneLaunch(live, w.Views), w.Files, new CardAgentResume(new OneLaunch(live), w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old), new CardSeatNotes(new CardAgentResume(new OneLaunch(live), w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old), new PassThroughScrubber()));
}
