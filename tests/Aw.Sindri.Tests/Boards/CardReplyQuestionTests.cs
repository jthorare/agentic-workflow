using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card whose run waits on an 'ask_owner' step (issue 5813): the card offers the question and its choices, and a choice answers the run.</summary>
[Trait("Lane", "integration")]
public sealed class CardReplyQuestionTests : IDisposable
{
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@3:12");
    private static readonly NodeId _ask = NodeId.From("signoff");

    private readonly TempHome _home = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    // the workflow leaves an 'ask_owner' node 'running' while it waits for the answer, so that is the state the card must find it in
    [Fact]
    public async Task A_running_step_that_asked_is_the_cards_question()
    {
        var w = await World.Start(_home.Path);

        var target = (await w.Targets.Resolve(w.Detail, automatic: false, Token)).Value;

        Assert.Equal(CardReplyTargets.QuestionRoute, target.Route);
        Assert.Equal("Approve the design?", target.Question);
        Assert.Equal(["approve-build", "revise", "hold"], target.Choices);
        Assert.Equal("Review passed.", target.Observed);
        Assert.Equal("approve-build", target.Recommended);
        Assert.Equal(("nightly@3:12", "signoff"), (target.Run, target.Node));
    }

    // why: an answer to a skill session's question is typed into that session, so the panel's terminal is where it goes (issue 5956)
    [Theory]
    [InlineData(null, false)]
    [InlineData("LCH-00000000000000000000000000000001", true)]
    public async Task A_question_says_whether_an_agent_session_asked_it(string? launch, bool inTerminal)
    {
        var w = await World.Start(_home.Path, launch is null ? null : LaunchId.From(launch));

        var target = (await w.Targets.Resolve(w.Detail, automatic: false, Token)).Value;

        Assert.Equal(inTerminal, target.AskedInTerminal);
    }

    [Fact]
    public async Task A_choice_sent_from_the_card_answers_the_run()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var target = (await w.Targets.Resolve(w.Detail, automatic: false, Token)).Value;

        var sent = await w.Replies.Handle(new ReplyToCardRequest(_card.Value, "11111111-1111-4111-8111-111111111111", "approve-build", ExpectedVersion: 1, target.Token), Token);

        Assert.Equal("delivered", sent.Value.Outcome);
        var answer = Assert.Single(w.Answerer.Answers);
        Assert.Equal(("approve-build", null), (answer.Choice, answer.Text));
    }

    private sealed record World(SliceHarness Slice, CardReplyTargets Targets, ReplyToCardService Replies, FakeGraphRunAnswerer Answerer, BoardCardDetail Detail)
    {
        public static async Task<World> Start(string home, LaunchId? asker = null)
        {
            var slice = new SliceHarness();
            var probe = new FakeProcessProbe();
            var stores = SqliteStores.Create(home, slice.Clock, probe);
            var grant = (await stores.Lease.Acquire(probe.Self(), Token)).Value;
            slice.Held.Hold(grant);
            var ledger = Assert.IsType<SqliteLedger>(stores.Ledger);
            var added = new BoardCardAdded(_card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null);
            _ = (await ledger.Append(slice.Events.Entry(EventTypes.BoardCardAdded, added, "board.card.added:crd-1"), grant, Token)).Value;
            var asked = new WorkflowQuestionPayload(_run, _ask, "Approve the design?", ["approve-build", "revise", "hold"], "hold", TimeoutAt: null, "service:workflow")
            {
                Observed = "Review passed.",
                Recommended = "approve-build",
                Launch = asker,
            };
            _ = (await ledger.Append(slice.Events.Entry(EventTypes.WorkflowQuestion, asked, QuestionAsks.Key(EventTypes.WorkflowQuestion, _run, _ask)), grant, Token)).Value;

            var runs = new InMemoryWorkflowRunStore(slice.Clock);
            var trigger = """{"kind":"board_binding","payload":{"cardId":"crd-1"}}""";
            var run = new WorkflowRun(_run, WorkflowId.From("WF-00000000000000000000000000000001"), 3, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null);
            _ = (await runs.Insert(run, Token)).Value;
            _ = (await runs.RecordNodeRun(new NodeRun(_run, _ask, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;

            var database = new LedgerDatabase(new SindriSettings(home, Path.Combine(home, "profile.yaml")), slice.Clock);
            var reader = new SqliteLedgerReader(database);
            var store = new CardReplyStore(new ReplyReservations(ledger, slice.Events, new FakeSindriHome(home), new PassThroughScrubber()), ledger, database, slice.Events);
            var views = new LiveRun(new WorkflowRunRow(_run, run.WorkflowId, 3, trigger, "running", Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: _ask, ItemId: null, Sequence: 1));
            var terminal = new NoCardReplies();
            var answerer = new FakeGraphRunAnswerer();
            var delivery = new QuestionDelivery(runs, new QuestionAsks(views, reader, slice.Events), new AnswerRoutes(answerer, new NoCardReplies()), ledger, slice.Held, slice.Events, new PassThroughScrubber());
            var targets = new CardReplyTargets(views, runs, reader, slice.Events, terminal, new FakeLaunchFiles());
            var replies = new ReplyToCardService(new OneCard(), targets, new CardReplySender(delivery, new CardTerminal(terminal, targets, new CardWakeTurns(slice.Clock))), new CardReplyRecords(store, reader, slice.Held), slice.Callers, new SqliteCardWakes(database), new CardReplyQueue(new SqliteCardWakes(database), new FakeLaunchFiles(), slice.Callers, targets, new PassThroughScrubber()));
            var detail = (await new OneCard().Get(_card, Token)).Value!;   // why: the stub always has the card
            return new World(slice, targets, replies, answerer, detail);
        }
    }

    private sealed class OneCard : IBoardCards
    {
        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken)
        {
            var row = new BoardCardRow(card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch);
            return ValueTask.FromResult(Results.Success<BoardCardDetail?>(new BoardCardDetail(row, [], [])));
        }

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>Views that hold one workflow run and no launch.</summary>
    private sealed class LiveRun(WorkflowRunRow run) : IViewReader
    {
        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>(run is TRow found ? [found] : []));

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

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
