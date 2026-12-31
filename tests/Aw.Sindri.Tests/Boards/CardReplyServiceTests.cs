using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A reply from a card to its agent's terminal, and its release, over a real ledger file with a stand-in terminal.</summary>
[Trait("Lane", "integration")]
public sealed partial class CardReplyServiceTests : IDisposable
{
    private const string First = "11111111-1111-4111-8111-111111111111";
    private const string Second = "22222222-2222-4222-8222-222222222222";
    private const string Line = "go on";

    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly LaunchId _launch = LaunchId.From("LCH-" + new string('a', 32));

    private static readonly LaunchId _runLaunch = LaunchId.From("LCH-" + new string('b', 32));

    private readonly TempHome _home = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task Sindris_own_message_goes_where_the_runs_agent_is_not_where_a_persons_reply_goes()
    {
        var w = await World.Start(_home.Path);
        var detail = (await new OneCard().Get(_card, Token)).Value!;
        var persons = (await w.Targets.Resolve(detail, automatic: false, Token)).Value;
        var runs = (await w.Targets.Resolve(detail, automatic: true, Token)).Value;
        using var service = w.Slice.Callers.EnterService("workflow");

        var stale = await w.Replies.Handle(new ReplyToCardRequest(_card.Value, First, Line, ExpectedVersion: 1, persons.Token), Token);
        var sent = await w.Replies.Handle(new ReplyToCardRequest(_card.Value, Second, Line, ExpectedVersion: 1, runs.Token), Token);

        Assert.Equal(_launch, persons.Terminal);
        Assert.Equal(_runLaunch, runs.Terminal);
        Assert.True(stale.IsError);
        Assert.Equal("delivered", sent.Value.Outcome);
    }

    [Fact]
    public async Task With_two_agents_on_a_card_the_reply_names_the_one_that_gets_it_before_and_after_the_send()
    {
        var w = await World.Start(_home.Path);
        var detail = (await new OneCard().Get(_card, Token)).Value!;
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var persons = (await w.Targets.Resolve(detail, automatic: false, Token)).Value;
        var runs = (await w.Targets.Resolve(detail, automatic: true, Token)).Value;
        var sent = await w.Reply(First);
        var again = await w.Reply(First);

        Assert.Equal("claude-code/" + LaunchSessionName.For(_launch), persons.Agent);   // why: the words of the card's own session link, so a person can match them
        Assert.Equal("claude-code/" + LaunchSessionName.For(_runLaunch), runs.Agent);
        Assert.Equal(persons.Agent, sent.Value.To);
        Assert.Null(again.Value.To);   // why: the second call typed nothing
    }

    [Fact]
    public async Task A_reply_is_sent_and_recorded_once_and_the_same_id_sends_nothing_again()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var first = await w.Reply(First);
        var again = await w.Reply(First);

        Assert.Equal("delivered", first.Value.Outcome);
        Assert.Equal("delivered", again.Value.Outcome);
        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal(1, await w.Count(EventTypes.BoardCardReplyRequested));
        Assert.Equal(1, await w.Count(EventTypes.BoardCardReplied));
    }

    [Fact]
    public async Task A_reply_to_a_waiting_skill_session_ends_by_naming_its_result_file()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var typed = new Terminal();
        var terminal = new ResultFileTerminal(typed, new SqliteLedgerReader(new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), w.Slice.Clock)), w.Slice.Events);
        var launch = LaunchId.From("LCH-00000000000000000000000000000001");
        var waiting = new LaunchOwnerWaiting(launch, ItemId.From("ITM-" + new string('a', 32)), "noResult", Text: null, "/home/nodes/one/.sindri-out/result-one.json");
        _ = (await w.Ledger.Append(w.Slice.Events.Entry(EventTypes.LaunchOwnerWaiting, waiting, $"launch.owner-waiting:{launch.Value}:1"), w.Slice.Held.Current!, Token)).Value;

        _ = await terminal.Send(launch, Line, Token);
        _ = await terminal.Send(launch, Line42, Token);

        // why: what follows a slash command is its argument, so it goes alone (issue 6782)
        Assert.Equal([Line + " Then overwrite /home/nodes/one/.sindri-out/result-one.json with your final result JSON, without a \"waiting\" key.", Line42], typed.Sent);
    }

    [Fact]
    public async Task An_uncertain_send_keeps_the_destination_until_it_is_released()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Terminal.Next = CardReplySend.Unknown;

        var lost = await w.Reply(First);
        var repeated = await w.Reply(First);
        w.Terminal.Next = CardReplySend.Sent;
        var blocked = await w.Reply(Second);

        Assert.Equal("uncertain", lost.Value.Outcome);
        Assert.Equal("uncertain", repeated.Value.Outcome);
        Assert.True(blocked.IsError);
        Assert.Contains("target_busy", blocked.Error.Message, StringComparison.Ordinal);
        _ = Assert.Single(w.Terminal.Sent);

        var released = await w.Release(First);
        var after = await w.Reply(First);
        var next = await w.Reply(Second);

        Assert.Equal(SindriErrors.ReplyNeedsNewId.Code, after.Error.Code);
        Assert.Equal("released", released.Value.Outcome);
        Assert.Equal("delivered", next.Value.Outcome);
        Assert.Equal(2, w.Terminal.Sent.Count);
        Assert.Equal(1, await w.Count(EventTypes.BoardCardReplyReconciled));
    }

    [Fact]
    public async Task A_send_whose_screen_cannot_be_read_needs_no_release_and_is_not_called_delivered()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Terminal.Next = CardReplySend.Unchecked;

        var first = await w.Reply(First);
        var repeated = await w.Reply(First);
        var next = await w.Reply(Second);

        Assert.Equal("sent", first.Value.Outcome);
        Assert.Equal("sent", repeated.Value.Outcome);
        Assert.Equal("sent", next.Value.Outcome);
        Assert.Equal(2, w.Terminal.Sent.Count);
    }

    [Fact]
    public async Task A_reply_to_an_agent_that_asks_to_pick_is_refused_and_says_so()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Terminal.Next = CardReplySend.Asking;

        var refused = await w.Reply(First);
        w.Terminal.Next = CardReplySend.Sent;
        var next = await w.Reply(Second);

        Assert.Contains("pick an option", refused.Error.Message, StringComparison.Ordinal);
        Assert.Equal("delivered", next.Value.Outcome);
    }

    [Fact]
    public async Task A_release_by_a_launched_session_names_that_launch()
    {
        var w = await World.Start(_home.Path);
        using (w.Slice.Callers.Enter(A.Caller().Human().Build()))
        {
            w.Terminal.Next = CardReplySend.Unknown;
            _ = await w.Reply(First);
        }

        using var session = w.Slice.Callers.Enter(A.Caller().Launched().Build());
        _ = await w.Release(First);

        var events = (await w.Ledger.ReadAfter(0, 1000, Token)).Value;
        var release = Assert.Single(events, static e => string.Equals(e.Envelope.Type, EventTypes.BoardCardReplyReconciled, StringComparison.Ordinal));
        Assert.Equal("session:launch:LCH-00000000000000000000000000000001", w.Slice.Events.Payload<BoardCardReplyReconciled>(release).Value.Caller);
    }

    [Fact]
    public async Task A_refusal_from_the_sender_is_recorded_and_frees_the_destination()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Terminal.Next = CardReplySend.Refused;

        var refused = await w.Reply(First);
        w.Terminal.Next = CardReplySend.Sent;
        var next = await w.Reply(Second);

        var repeated = await w.Reply(First);

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, refused.Error.Code);
        Assert.Equal(SindriErrors.ReplyNeedsNewId.Code, repeated.Error.Code);
        Assert.EndsWith("this reply was refused; send it again with a new id", repeated.Error.Message, StringComparison.Ordinal);
        Assert.Equal(1, await w.Count(EventTypes.BoardCardReplyRejected));
        Assert.Equal("delivered", next.Value.Outcome);
    }

    [Fact]
    public async Task A_second_reply_while_the_first_is_still_sending_types_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var typing = new TaskCompletionSource<CardReplySend>(TaskCreationOptions.RunContinuationsAsynchronously);
        w.Terminal.Hold = typing.Task;

        var first = w.Reply(First);
        await w.Terminal.Reached.Task.WaitAsync(Token);
        var same = await w.Reply(First);
        var other = await w.Reply(Second);
        typing.SetResult(CardReplySend.Sent);

        Assert.Equal("uncertain", same.Value.Outcome);
        Assert.True(other.IsError);
        Assert.Contains("target_busy", other.Error.Message, StringComparison.Ordinal);
        Assert.Equal("delivered", (await first).Value.Outcome);
        _ = Assert.Single(w.Terminal.Sent);
    }

    private sealed class Terminal : ICardReplyTerminal
    {
        public CardReplySend Next { get; set; } = CardReplySend.Sent;

        public TerminalInput Now { get; set; } = TerminalInput.Ready;

        public bool EmptyBox { get; set; } = true;

        public string? IdleProvider { get; set; }

        public Func<TerminalInput>? DuringInput { get; set; }

        public Func<bool>? DuringCapture { get; set; }

        public ValueTask<bool> HasIdlePrompt(LaunchId launch, AgentId provider, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Now == TerminalInput.Ready && string.Equals(IdleProvider, provider.Value, StringComparison.Ordinal) && (DuringCapture?.Invoke() ?? true));

        public bool Drawn { get; set; } = true;

        /// <summary>Whether the typed line still stands in the box.</summary>
        public bool Holding { get; set; }

        /// <summary>When set, a send stays open until this completes.</summary>
        public Task<CardReplySend>? Hold { get; set; }

        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<string> Sent { get; } = [];

        public List<LaunchId> SentTo { get; } = [];

        public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(DuringInput?.Invoke() ?? Now);

        public ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(EmptyBox);

        public ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Drawn);

        public ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) => ValueTask.FromResult(Holding);

        public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken)
        {
            Sent.Add(line);
            SentTo.Add(launch);
            _ = Reached.TrySetResult();
            return Hold is { } held ? new ValueTask<CardReplySend>(held) : ValueTask.FromResult(Next);
        }
    }

    [Fact]
    public async Task A_launched_sessions_reply_and_release_are_recorded_under_that_session()
    {
        var w = await World.Start(_home.Path);
        var session = A.Caller().Launched(_launch.Value).InRepo("web").Build();
        using var caller = w.Slice.Callers.Enter(session);
        w.Terminal.Next = CardReplySend.Unknown;

        _ = await w.Reply(First);
        var released = await w.Release(First);

        Assert.True(released.IsSuccess, released.IsError ? released.Error.Message : null);
        var events = (await w.Ledger.ReadAfter(0, 1000, Token)).Value.Where(static e => e.Envelope.Type != EventTypes.BoardCardAdded).ToList();
        Assert.NotEmpty(events);
        Assert.All(events, e => Assert.Equal(session.Actor, e.Envelope.Actor));
    }

    [Fact]
    public async Task A_reply_sent_again_while_it_waits_is_queued_once_and_another_text_is_refused()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Line)));
        _ = await w.Wakes.Add(new NewCardWake(_card, First, fingerprint, Line, "phone"), Token);

        var again = await w.Reply(First, Line, ["queued"]);
        var older = await w.Reply(First, Line);
        var other = await w.Reply(First, "something else", ["queued"]);

        Assert.Equal("queued", again.Value.Outcome);
        Assert.NotNull(again.Value.Note);
        Assert.Equal("queued", older.Value.Outcome);
        Assert.Equal("SND-WAKE-005", other.Error.Code);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_session_link_written_with_a_colon_reaches_the_agent()
    {
        var w = await World.Start(_home.Path);
        var card = new OneCard("claude-code:" + LaunchSessionName.For(_launch));

        var resolved = await w.Targets.Resolve((await card.Get(_card, Token)).Value!, automatic: false, Token);

        Assert.True(resolved.IsSuccess, resolved.IsError ? resolved.Error.Message : null);
    }

    [Fact]
    public async Task A_linked_session_that_sindri_cannot_reach_is_named_in_the_refusal()
    {
        var w = await World.Start(_home.Path);
        var card = new OneCard("claude-code:11111111-1111-4111-8111-111111111111");

        var resolved = await w.Targets.Resolve((await card.Get(_card, Token)).Value!, automatic: false, Token);

        Assert.Contains("write in its terminal", resolved.Error.Message, StringComparison.Ordinal);
    }

    private sealed partial record World(SliceHarness Slice, SqliteLedger Ledger, Terminal Terminal, CardReplyTargets Targets, ReplyToCardService Replies, ReleaseCardReplyService Releases, SqliteCardWakes Wakes, FakeLaunchFiles Files, CardWakeDelivery Delivery)
    {
        /// <summary>Reads the world's ledger.</summary>
        public SqliteLedgerReader LedgerReader { get; init; } = null!;

        /// <summary>What the card's column says.</summary>
        internal SaidBrief Briefs { get; init; } = null!;

        internal CardBriefing Briefing { get; init; } = null!;

        public static async Task<World> Start(string home, ILaunchFiles? real = null, string? session = null)
        {
            var slice = new SliceHarness();
            var probe = new FakeProcessProbe();
            var stores = SqliteStores.Create(home, slice.Clock, probe);
            var grant = (await stores.Lease.Acquire(probe.Self(), Token)).Value;
            slice.Held.Hold(grant);
            var ledger = Assert.IsType<SqliteLedger>(stores.Ledger);
            var added = new BoardCardAdded(_card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null);
            _ = (await ledger.Append(slice.Events.Entry(EventTypes.BoardCardAdded, added, "board.card.added:crd-1"), grant, Token)).Value;

            var database = new LedgerDatabase(new SindriSettings(home, Path.Combine(home, "profile.yaml")), slice.Clock);
            var reader = new SqliteLedgerReader(database);
            var store = new CardReplyStore(new ReplyReservations(ledger, slice.Events, new FakeSindriHome(home), new PassThroughScrubber()), ledger, database, slice.Events);
            var records = new CardReplyRecords(store, reader, slice.Held);
            var terminal = new Terminal();
            var views = new LiveLaunch();

            // why: a card whose agent runs in a terminal never asks the workflow, so these two ports are never called
            var wakes = new SqliteCardWakes(database);
            var files = new FakeLaunchFiles();
            var hooks = real ?? files;
            var targets = new CardReplyTargets(views, null!, reader, slice.Events, terminal, hooks);
            var briefs = new SaidBrief();
            var briefing = new CardBriefing(briefs, targets, hooks, new CardBriefRecords(ledger, slice.Events, slice.Held, Microsoft.Extensions.Logging.Abstractions.NullLogger<CardBriefRecords>.Instance), new OneCard(session), new PassThroughScrubber(), Microsoft.Extensions.Logging.Abstractions.NullLogger<CardBriefing>.Instance);
            var replies = new ReplyToCardService(new OneCard(session), targets, new CardReplySender(null!, new CardTerminal(terminal, targets), briefing), records, slice.Callers, wakes, new CardReplyQueue(wakes, hooks, slice.Callers, targets, new HidesOnePassword()));
            var cards = new OneCard(session);
            var delivery = new CardWakeDelivery(new CardWakePorts(wakes, new Host.Boards.BoardWakeHistoryAdapter(new Infrastructure.Ledger.CardWakeHistory(ledger, slice.Events, new PassThroughScrubber(), slice.Held)), cards, hooks, new CardTerminal(terminal, targets)), targets, new CardWakeTurns(slice.Clock), slice.Clock);
            return new World(slice, ledger, terminal, targets, replies, new ReleaseCardReplyService(records, wakes, slice.Callers), wakes, files, delivery) { Views = views, Cards = cards, LedgerReader = reader, Briefs = briefs, Briefing = briefing };
        }

        public async Task<Result<ReplyToCardResponse>> Reply(string id, string text = Line, IReadOnlyList<string>? accepts = null)
        {
            var detail = (await new OneCard().Get(_card, Token)).Value!;   // why: the stub always has the card
            var resolved = await Targets.Resolve(detail, automatic: false, Token);
            return await Replies.Handle(new ReplyToCardRequest(_card.Value, id, text, ExpectedVersion: 1, resolved.Value.Token, accepts), Token);
        }

        public async Task<Result<ReplyToCardResponse>> Release(string id) => await Releases.Handle(new ReleaseCardReplyRequest(_card.Value, id), Token);

        public async Task<int> Count(string type) => (await Ledger.ReadAfter(0, 1000, Token)).Value.Count(e => string.Equals(e.Envelope.Type, type, StringComparison.Ordinal));
    }

    private sealed class HidesOnePassword : ITextScrubber
    {
        public string Scrub(string text) => text.Replace("hunter2", "[redacted]", StringComparison.Ordinal);
    }

    private sealed class OneCard(string? session = null) : IBoardCards
    {
        public BoardCardId? Broken { get; set; }

        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken)
        {
            if (card == Broken)
            {
                return ValueTask.FromResult<Result<BoardCardDetail?>>(SindriErrors.CardNotFound.With("broken on purpose"));
            }

            var row = new BoardCardRow(card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch);
            var link = new BoardCardLinkView("session", session ?? ("claude-code/" + LaunchSessionName.For(_launch)), KnownInstants.Epoch, From: null, Primary: false);
            var runs = "claude-code/" + LaunchSessionName.For(_runLaunch);
            return ValueTask.FromResult(Results.Success<BoardCardDetail?>(new BoardCardDetail(row, [link], session is null ? [Linked(card, link.Reference, "human:cli", 2), Linked(card, runs, "service:workflow", 1)] : [Linked(card, session, "human:cli", 2)])));
        }

        private static BoardCardHistoryRow Linked(BoardCardId card, string reference, string actor, long sequence) =>
            new(card, BoardId.From("brd-1"), sequence, KnownInstants.Epoch, actor, BoardCardChange.Linked, BoardCardTarget.Of(BoardCardLinkKind.Session, reference));

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<BoardCardWritten>(null!));

        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>Views that hold one live launch and no workflow run.</summary>
    private sealed class LiveLaunch : IViewReader
    {
        /// <summary>The agent of both launches.</summary>
        public AgentId Target { get; set; } = AgentId.From("claude-code");

        /// <summary>When set, both launches report this session: one conversation, resumed.</summary>
        public SessionId? Session { get; set; }

        /// <summary>How both launches began.</summary>
        public LaunchMode Mode { get; set; } = LaunchMode.Open;

        /// <summary>The launches whose session has ended.</summary>
        public HashSet<LaunchId> Ended { get; } = [];

        /// <summary>The launches that don't exist yet.</summary>
        public HashSet<LaunchId> Unborn { get; } = [];

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class
        {
            TRow[] rows = [.. new[] { Row(_launch, sequence: 1), Row(_runLaunch, sequence: 2) }.Where(r => !Unborn.Contains(r.Id)).Select(r => r with { Target = Target, Mode = Mode, SessionId = Session, Ended = Ended.Contains(r.Id) ? new LaunchEnd(SessionEndReason.Exit, ExitCode: 0, KnownInstants.Epoch) : null }).OfType<TRow>()];
            return ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>(rows));
        }

        private static LaunchRow Row(LaunchId launch, long sequence) => new(
            launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "engine", LaunchState.Started,
            KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: null, ReportedSessionId: null,
            TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null,
            new LaunchStep(), sequence);

        public async ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class
        {
            var listed = await List<LaunchRow>(view, cancellationToken).ConfigureAwait(false);
            return Results.Success(listed.Value.FirstOrDefault(r => string.Equals(r.Id.Value, key, StringComparison.Ordinal)) as TRow);
        }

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
