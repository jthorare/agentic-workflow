using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Infrastructure.Views;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Boards;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>
/// One run that asks one question, its board card and its worktree, on the real ledger events and projections (issue 5251): the question is read by the real source and raised as a Home row by the real
/// rule, and the act goes through the real delivery to a fake workflow.
/// </summary>
internal sealed class DecisionHarness
{
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private long _projected;

    internal DecisionHarness()
    {
        Runs = new InMemoryWorkflowRunStore(Views.Slice.Clock);
    }

    internal static WorkflowRunId Run { get; } = WorkflowRunId.From("ship@1:4");

    internal static HomeRowId Row { get; } = HomeRowId.From("need:run:ship@1:4/ask");

    internal static BoardId Board { get; } = BoardId.From("brd-1");

    internal ViewsHarness Views { get; } = new();

    internal SliceHarness Slice => Views.Slice;

    internal InMemoryWorkflowRunStore Runs { get; }

    internal FakeGraphRunAnswerer Answerer { get; } = new();

    internal FakeMetaOwnerAnswerer MetaAnswers { get; } = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal DecisionAsks Asks() => new(Views.Views, Slice.Store, Runs, Slice.Events, new PassThroughScrubber(), Slice.Clock);

    internal ActOnDecisionService Acts() => new(
        new SqliteHomeView(Views.Views), Asks(), new CallerAnswers(Delivery(), Slice.Callers, Views.Views), new DecisionMarks(Slice.Store, Slice.Held, Slice.Events, new HomeRowWriter(Slice.Store, Slice.Events), new PassThroughScrubber(), Slice.Clock),
        new MetaQuestionWriteBack(MetaAnswers, Slice.Callers), Slice.Callers, Slice.Clock);

    internal QuestionDelivery Delivery() => new(Runs, new QuestionAsks(Views.Views, Slice.Store, Slice.Events), new AnswerRoutes(Answerer, new NoCardReplies()), Slice.Store, Slice.Held, Slice.Events, new PassThroughScrubber());

    /// <summary>The question a test asks: a choice with a recommendation, or a free question when <paramref name="free"/>.</summary>
    internal static WorkflowQuestionPayload Question(bool free = false, DateTimeOffset? until = null) =>
        new(Run, NodeId.From("ask"), "Ship the release?", free ? [] : ["yes", "no"], Default: free ? null : "no", until, "service:workflow")
        {
            Observed = "Two of 412 tests fail on main.",
            Recommended = free ? null : "no",
            Tradeoff = free ? null : "The release waits a day.",
            Proof = ["https://ci.example/run/7"],
        };

    /// <summary>Takes the lease, starts the run, adds the card and its worktree, asks <paramref name="question"/> and puts it on Home, linked to the card.</summary>
    internal async Task Ask(WorkflowQuestionPayload? question = null)
    {
        _ = await Slice.HoldLease();
        var run = new WorkflowRun(Run, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, Slice.Clock.GetUtcNow(), EndedAt: null);
        _ = (await Runs.Insert(run, Token)).Value;
        await Append(EventTypes.BoardCreated, new BoardCreated(Board, "Work", ["Todo", "Done"], Repo: null), "board");
        await Append(EventTypes.BoardCardAdded, new BoardCardAdded(_card, Board, "Todo", "Ship it", IssueKey: null, PrimaryPr: null), "card");
        await Append(EventTypes.WorktreeTracked, new WorktreeTracked(WorktreeId.From("wt_0123456789ab"), "jthorare/web", "/work/web-1", "feat/ship", Session: null, _card, PrimaryPr: null), "tree");
        await Append(EventTypes.WorkflowQuestion, question ?? Question(), "workflow.question:ship@1:4:ask");
        var read = await new WorkflowQuestionSource(Views.Views, Runs).Read([], Slice.Clock.GetUtcNow(), Token);
        await Raise(Assert.Single(read.Sightings) with { Card = HomeRowId.From("card:" + _card.Value) });
    }

    /// <summary>Puts a decision on Home as the collector does.</summary>
    internal async Task Raise(HomeSighting sighting)
    {
        var now = Slice.Clock.GetUtcNow();
        var grant = Slice.Held.Current ?? await Slice.HoldLease();
        _ = (await new HomeRowWriter(Slice.Store, Slice.Events).Write(HomeDecisionReconcile.Plan([sighting], reads: [], held: [], now), new ScheduledRun(grant, now), Token)).Value;
        await Project();
    }

    internal Task MoveCard() => Append(EventTypes.BoardCardMoved, new BoardCardMoved(_card, "Done", Version: 2), "card-moved");

    internal async Task Append<TPayload>(string type, TPayload payload, string key)
    {
        _ = (await Slice.Store.Append(Slice.Events.Entry(type, payload, key), Slice.Held.Current!, Token)).Value;   // why: every caller holds the lease first
        await Project();
    }

    /// <summary>The projector's fold of every event the ledger got since the last fold.</summary>
    internal async Task Project()
    {
        IReadOnlyList<LedgerEvent> page = [.. (await Slice.Store.ReadAfter(_projected, 1000, Token)).Value];
        if (page.Count > 0)
        {
            await Views.Apply(page);
            _projected = page[^1].Sequence;
        }
    }

    /// <summary>The decision's row as the views hold it.</summary>
    internal async Task<HomeRow> Held(HomeRowId? id = null) => (await new SqliteHomeView(Views.Views).Get(id ?? Row, Token)).Value!;   // why: the harness raised it

    /// <summary>The versions a person who reads the decision now would send back.</summary>
    internal async Task<DecisionExpect> Seen(HomeRowId? id = null)
    {
        var ask = (await Asks().Read(await Held(id), Token)).Value!;   // why: the row is a decision
        return new DecisionExpect(ask.Expect.Ask, ask.Expect.Evidence, ask.Expect.Card);
    }

    internal IReadOnlyList<string> Types() => [.. Slice.Store.Events.Select(static e => e.Envelope.Type)];

    internal IDisposable Human() => Slice.Callers.Enter(A.Caller().Human().Build());
}
