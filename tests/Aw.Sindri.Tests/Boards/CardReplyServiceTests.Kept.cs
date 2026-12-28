using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// What a refused wake says about its message (issue 6030, seam 1): the request id is looked up before the card's state, and every refusal after
/// that lookup says in 'kept' whether the queue holds the message.
/// </summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task A_known_request_gets_its_answer_again_after_the_card_became_hands_off()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var first = await Waker(w).Handle(Wake(First), Token);
        var again = await Waker(w, handsOff: true).Handle(Wake(First), Token);
        var fresh = await Waker(w, handsOff: true).Handle(Wake(Second), Token);

        Assert.Equal(("delivered", "delivered"), (first.Value.Outcome, again.Value.Outcome));
        Assert.Equal(("SND-BOARD-003", false), (fresh.Error.Code, Kept(fresh.Error)));
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_session_learns_nothing_about_the_message_of_a_card_that_is_not_its_own()
    {
        var w = await World.Start(_home.Path);
        using (w.Slice.Callers.Enter(A.Caller().Human().Build()))
        {
            _ = await Waker(w).Handle(Wake(First), Token);
        }

        using var stranger = w.Slice.Callers.Enter(A.Caller().Launched("LCH-" + new string('b', 32)).Build());
        var asked = await Waker(w).Handle(Wake(First, "mate"), Token);

        Assert.Equal("SND-WAKE-007", asked.Error.Code);
        Assert.Null(asked.Error.Extensions);
    }

    [Fact]
    public async Task An_agent_that_takes_no_line_is_refused_with_SND_WAKE_001_and_its_message_is_kept()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = DeafWaker(w);

        var refused = await waker.Handle(Wake(First), Token);
        var again = await waker.Handle(Wake(First), Token);

        Assert.Equal(("SND-WAKE-001", true), (refused.Error.Code, Kept(refused.Error)));
        var row = (await w.Wakes.Find(First, Token)).Value!;
        Assert.Equal((CardWakeState.Waiting, _launch.Value), (row.State, row.Launch));   // why: kept for the agent the person saw, never for one that starts later
        Assert.Equal("queued", again.Value.Outcome);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_wake_with_no_agent_to_name_keeps_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await DeafWaker(w, running: false).Handle(Wake(First), Token);

        Assert.Equal(("SND-WAKE-099", false), (refused.Error.Code, Kept(refused.Error)));
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
    }

    [Fact]
    public async Task A_refusal_of_the_queue_says_that_nothing_was_kept_and_one_before_the_lookup_says_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Terminal.Next = CardReplySend.Unknown;
        var waker = Waker(w);
        _ = await waker.Handle(Wake(First), Token);

        var behind = await waker.Handle(Wake(Second), Token);
        var reused = await waker.Handle(Wake(First, text: "something else"), Token);
        var shape = await waker.Handle(Wake("not an id"), Token);

        Assert.Equal(("SND-WAKE-008", false), (behind.Error.Code, Kept(behind.Error)));
        Assert.Equal(("SND-WAKE-005", true), (reused.Error.Code, Kept(reused.Error)));
        Assert.Null(shape.Error.Extensions);
        Assert.Null((await w.Wakes.Find(Second, Token)).Value);
    }

    [Fact]
    public async Task A_message_of_a_person_goes_only_to_the_agent_that_person_saw()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var gone = "LCH-" + new string('c', 32);
        _ = await w.Wakes.Add(new NewCardWake(_card, First, "hash", "for the agent before", "owner") { Launch = gone }, Token);

        var next = await Waker(w).Handle(Wake(Second), Token);
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);
        var waiting = Assert.Single((await Seat(w)).Value.Waiting);

        Assert.Equal("delivered", next.Value.Outcome);
        Assert.Equal(_launch.Value, (await w.Wakes.Find(Second, Token)).Value!.Launch);
        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal((First, true), (waiting.Request, waiting.Note is not null));
    }

    private static bool? Kept(Error refusal) =>
        refusal.Extensions?.Where(static m => string.Equals(m.Key, "kept", StringComparison.Ordinal)).Select(static m => (bool?)(m.Value.ValueKind == JsonValueKind.True)).FirstOrDefault();

    private static WakeCardAgentService DeafWaker(World w, bool running = true)
    {
        var gate = new FakeCardAutomationGate();
        gate.Put(new BoardCardRow(_card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch));

        // why: a card whose agent runs in a terminal never reaches the run store, the ledger or the event factory
        var targets = new CardReplyTargets(new OneLaunch(running, w.Views), null!, null!, null!, new NoInput(), w.Files);
        var live = new CardLiveAgent(targets, w.Wakes, w.Delivery, new OneLaunch(over: w.Views), w.Files, new PassThroughScrubber(), new CardAgentStarts(new CardAgentResume(new OneLaunch(running), w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), new OneCard(), w.Old), w.Wakes, new PassThroughScrubber()));
        return new WakeCardAgentService(new OneCard(), gate, w.Wakes, new WakeRights(w.Slice.Callers, live), live);
    }

    /// <summary>A terminal in scroll mode, or one whose state nobody knows: it takes no line.</summary>
    private sealed class NoInput : ICardReplyTerminal
    {
        public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(TerminalInput.Scrolled);

        public ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(false);

        public ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(true);

        public ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) => ValueTask.FromResult(false);

        public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
