using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A wake of a card whose agent has ended (issue 6030): the old conversation goes on in one new session, and the message goes in once.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Conversation = "0b0b0b0b-0b0b-4b0b-8b0b-0b0b0b0b0b0b";

    [Fact]
    public async Task An_ended_agent_is_resumed_and_the_message_waits_for_the_new_session()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Exit));

        var told = await Waker(w, views).Handle(Wake(First), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("resumed", "same", asked.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
        Assert.Equal((LaunchMode.Resume, (LaunchId?)_launch, "claude-code"), (asked.Mode, asked.Resumes, asked.Target.Value));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task Two_wakes_of_an_ended_agent_start_one_session()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = Waker(w, new Launches(Ended(SessionEndReason.Exit)));

        var first = await waker.Handle(Wake(First), Token);
        var second = await waker.Handle(Wake(Second, text: "and then this"), Token);
        var repeated = await waker.Handle(Wake(First), Token);

        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("resumed", "queued", "queued"), (first.Value.Outcome, second.Value.Outcome, repeated.Value.Outcome));
        Assert.Equal(asked.Launch.Value, second.Value.Launch);
    }

    [Fact]
    public async Task The_resumed_session_gets_the_waiting_message_once()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var views = new Launches(Ended(SessionEndReason.Exit));
        _ = await Waker(w, views).Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));

        views.Rows.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Mode = LaunchMode.Resume, Ended = null, OutcomeAt = KnownInstants.Epoch, Sequence = 2 });
        var delivery = Delivery(w, views);
        Assert.True((await delivery.Pass(Token)).IsSuccess);
        Assert.True((await delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal(asked.Launch.Value, (await w.Wakes.Find(First, Token)).Value!.Launch);
    }

    [Theory]
    [InlineData(SessionEndReason.Lost)]
    [InlineData(SessionEndReason.Idle)]
    public async Task An_agent_with_no_proven_end_is_not_brought_back(SessionEndReason reason)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await Waker(w, new Launches(Ended(reason))).Handle(Wake(First), Token);

        Assert.Equal("SND-WAKE-001", refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
    }

    [Fact]
    public async Task A_session_link_that_no_launch_matches_starts_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var card = new OneCard("claude-code:11111111-1111-4111-8111-111111111111");

        var refused = await Waker(w, new Launches(), card).Handle(Wake(First), Token);

        Assert.Equal("SND-WAKE-001", refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task The_seat_of_an_ended_agent_that_can_go_on_has_the_route_wake()
    {
        var w = await World.Start(_home.Path);
        var views = new Launches(Ended(SessionEndReason.Exit));
        var seats = new CardSeats(new CardReplyTargets(views, null!, null!, null!, w.Terminal), w.Wakes, views, w.Files, new CardAgentResume(views, w.Ledger, w.Slice.Events, w.Slice.Held));

        var seat = (await seats.Read((await new OneCard().Get(_card, Token)).Value!, Token)).Value;

        Assert.Equal(("ended", "wake", true), (seat.State, seat.Route, seat.Resumable));
        Assert.Null(seat.Refusal);
    }

    private static LaunchRow Ended(SessionEndReason reason) => new(
        _launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "click", LaunchState.Started,
        KnownInstants.Epoch, OutcomeAt: KnownInstants.Epoch, Code: null, Message: null, Stage: null, SessionId.From(Conversation), ReportedSessionId: null,
        TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, new LaunchEnd(reason, ExitCode: 0, KnownInstants.Epoch),
        new LaunchStep(), Sequence: 1);

    private static CardWakeDelivery Delivery(World w, Launches views) => new(
        new CardWakePorts(w.Wakes, new CardWakeHistory(w.Ledger, w.Slice.Events, new PassThroughScrubber(), w.Slice.Held), new OneCard(), w.Files, w.Terminal),
        new CardReplyTargets(views, null!, null!, null!, w.Terminal), new CardWakeTurns(), w.Slice.Clock);

    private static WakeCardAgentService Waker(World w, Launches views, OneCard? card = null)
    {
        var cards = card ?? new OneCard();
        var gate = new FakeCardAutomationGate();
        gate.Put(new BoardCardRow(_card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch));
        var targets = new CardReplyTargets(views, null!, null!, null!, w.Terminal);
        var resume = new CardAgentResume(views, w.Ledger, w.Slice.Events, w.Slice.Held);
        var live = new CardLiveAgent(targets, w.Wakes, Delivery(w, views), views, w.Files, new PassThroughScrubber(), resume);
        return new WakeCardAgentService(cards, gate, w.Wakes, new WakeRights(w.Slice.Callers, live), live);
    }

    private static async Task<IReadOnlyList<ItemOpenRequested>> Requests(World w) =>
    [
        .. (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.ItemOpenRequested, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<ItemOpenRequested>(e).Value),
    ];

    /// <summary>The launches view alone, with the rows a test gives it; no workflow run.</summary>
    private sealed class Launches(params LaunchRow[] rows) : IViewReader
    {
        public List<LaunchRow> Rows { get; } = [.. rows];

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. Rows.OfType<TRow>()]));

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success(Rows.Where(r => string.Equals(r.Id.Value, key, StringComparison.Ordinal)).OfType<TRow>().FirstOrDefault()));

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
