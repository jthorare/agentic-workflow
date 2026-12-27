using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Live workflow step progress, elapsed start times, and session heartbeat/stale metadata on <see cref="BoardCardRunSummary"/> (issue 5726).</summary>
public sealed class CardRunProgressTests
{
    private static readonly BoardId _board = BoardId.From("brd-progress");
    private static readonly WorkflowId _wfId = WorkflowId.From("WF-00000000000000000000000000005726");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("stage-build");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();
    private readonly InMemorySessionSnapshot _snapshot = new();
    private readonly FakeFleetStates _fleet = new();
    private readonly FakeLaunchFiles _launchFiles = new();
    private readonly LaunchLiveness _liveness = new();
    private readonly InMemoryWorkflowRunStore _runStore;
    private readonly InMemoryWorkflowStore _workflowStore;

    public CardRunProgressTests()
    {
        _runStore = new InMemoryWorkflowRunStore(_h.Slice.Clock);
        _workflowStore = new InMemoryWorkflowStore(_h.Slice.Clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private CardStepSeats Seats => field ??= new CardStepSeats(_h.Slice.Clock);

    private GetBoardsService Service() => new(
        _h.Views,
        new BoardReading(
            _h.Views,
            new OpenPrBoardComposer(_h.Views, _facts, new NoSummaries(), _h.Slice.Profiles, _h.Slice.Clock, new BoardLiveSources(_fleet, _snapshot)),
            new CardStatuses(_snapshot, _h.Slice.Clock),
            _launchFiles,
            new CardRunProgressReader(_liveness, _runStore, _workflowStore, _h.Slice.Clock, new QuestionAsks(_h.Views, _h.Slice.Store, _h.Slice.Events), seats: Seats)),
        new DefaultBoards(new BoardRepos(_h.Slice.Profiles, new FakeRepoScanTree(), _h.Slice.Clock, new DefaultBoardsSeen()), new BoardWriter(_h.Slice.Store, _h.Slice.Held, _h.Slice.Events), _h.Progress, new DefaultBoardsSeen()),
        _h.Progress,
        new FixedCallerContextAccessor(A.Caller().Human().Build()));

    private async Task SeedBoardAndWorkflow(BoardCardId cardId, params GraphNode[] more)
    {
        var profile = new SindriProfile(1, "thor", Review: new PrReviewSettings(Login: "thor"));
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "In Progress", "Done"], Repo: null));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(cardId, _board, "In Progress", "Ship progress", IssueKey: "GH-5726", PrimaryPr: null));
        _ = _facts.With(new ReviewFactsSnapshot([], new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

        var spec = new GraphSpec(
            Version: 1,
            Name: "Stage Build",
            Description: null,
            Concurrency: null,
            Resources: null,
            Nodes:
            [
                new GraphNode(NodeId.From("start"), "manual", Title: null, []),
                new GraphNode(NodeId.From("review_2"), "run_skill", Title: "Review PR", new JsonObject { ["skill"] = "review" }),
                new GraphNode(NodeId.From("bugfix"), "run_skill", Title: "Fix bug", new JsonObject { ["skill"] = "bugfix" }),
                new GraphNode(NodeId.From("wait_ci_1"), "pr_wait", Title: null, []),
                .. more,
            ],
            Edges:
            [
                new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("bugfix")),
                new GraphEdge(NodeId.From("bugfix"), Output: null, NodeId.From("wait_ci_1")),
                new GraphEdge(NodeId.From("wait_ci_1"), Output: null, NodeId.From("review_2")),
            ]);
        Assert.True((await _workflowStore.Create(_wfId, _slug, spec, "owner", Token)).IsSuccess);
    }

    private Task FoldLaunch(LaunchId launchId, WorkflowRunId runId, string node) =>
        _h.Fold(EventTypes.LaunchStarted, new LaunchStarted(
            launchId, A.FirstItemId, LaunchMode.Open, AgentId.From("antigravity"), SessionId: null, "sindri ITM-1",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux", "attach"], CatalogSource.Builtin, "hash")
        { Run = runId.Value, Node = node });

    private ValueTask<Result<NodeRun>> RecordStep(WorkflowRunId runId, string node, NodeRunStatus status, DateTimeOffset start, DateTimeOffset? end = null, string? error = null) =>
        _runStore.RecordNodeRun(new NodeRun(runId, NodeId.From(node), 0, status, Input: null, Output: null, Truncated: false, error, Usage: null, StartedAt: start, EndedAt: end), Token);

    [Fact, Trait("Lane", "unit")]
    public async Task Running_card_exposes_topological_steps_active_node_and_live_heartbeat_and_round_trips_json()
    {
        var cardId = BoardCardId.From("crd-live-1");
        await SeedBoardAndWorkflow(cardId);
        var runId = WorkflowRunId.From("stage-build@1:1");
        const string trigger = """{"kind":"board_binding","payload":{"cardId":"crd-live-1"}}""";
        var t0 = _h.Slice.Clock.GetUtcNow();
        var (tStep2, tBeat) = (t0.AddMinutes(2), t0.AddMinutes(5));

        _ = await _runStore.Insert(new WorkflowRun(runId, _wfId, Revision: 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, t0, EndedAt: null), Token);
        _ = await RecordStep(runId, "start", NodeRunStatus.Succeeded, t0, t0);
        _ = await RecordStep(runId, "bugfix", NodeRunStatus.Succeeded, t0, tStep2);
        _ = await RecordStep(runId, "wait_ci_1", NodeRunStatus.Running, tStep2);
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, _wfId, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        await FoldLaunch(A.FirstLaunchId, runId, "wait_ci_1");
        _liveness.Beat(A.FirstLaunchId, tBeat);

        var run = Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards).LatestRun!;
        Assert.Equal((NodeId.From("wait_ci_1"), "wait_ci_1", tStep2, 1, 3), (run.CurrentStepId, run.CurrentStepTitle, run.CurrentStepStartedAt, run.CompletedSteps, run.TotalSteps));
        Assert.Equal((tBeat, (int)LaunchRules.LostAfter.TotalSeconds), (run.LastActivityAt, run.StaleAfterSeconds));
        Assert.Equal(
            [
                new BoardCardRunStep(NodeId.From("bugfix"), "Fix bug", "succeeded", t0, tStep2, 120),
                new BoardCardRunStep(NodeId.From("wait_ci_1"), "wait_ci_1", "running", tStep2),
                new BoardCardRunStep(NodeId.From("review_2"), "Review PR", "pending"),
            ],
            run.Steps);

        var roundTripped = AwJson.Deserialize<BoardCardRunSummary>(AwJson.Serialize(run, SliceHarness.Json), SliceHarness.Json).Value;
        Assert.Equal((run.CurrentStepId, run.CurrentStepTitle, run.CompletedSteps, run.TotalSteps, run.LastActivityAt, run.StaleAfterSeconds),
            (roundTripped.CurrentStepId, roundTripped.CurrentStepTitle, roundTripped.CompletedSteps, roundTripped.TotalSteps, roundTripped.LastActivityAt, roundTripped.StaleAfterSeconds));
        Assert.Equal(run.Steps, roundTripped.Steps);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Idle_turn_without_tool_surfaces_turn_end_as_last_activity_while_waiting_marks_step_waiting()
    {
        var cardId = BoardCardId.From("crd-idle-1");
        await SeedBoardAndWorkflow(cardId);
        var runId = WorkflowRunId.From("stage-build@1:2");
        const string trigger = """{"kind":"board_binding","payload":{"cardId":"crd-idle-1"}}""";
        var t0 = _h.Slice.Clock.GetUtcNow();
        var (tIdle, tShellBeat) = (t0.AddMinutes(3), t0.AddMinutes(8));

        _ = await _runStore.Insert(new WorkflowRun(runId, _wfId, Revision: 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, t0, EndedAt: null), Token);
        _ = await RecordStep(runId, "bugfix", NodeRunStatus.Running, t0);
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, _wfId, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        await FoldLaunch(A.FirstLaunchId, runId, "bugfix");

        _liveness.Beat(A.FirstLaunchId, tShellBeat);
        _launchFiles.EndTurn(A.FirstLaunchId, tIdle);
        var idleRun = Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards).LatestRun!;
        Assert.Equal(("running", NodeId.From("bugfix"), "Fix bug", tIdle, 120), (idleRun.Status, idleRun.CurrentStepId, idleRun.CurrentStepTitle, idleRun.LastActivityAt, idleRun.StaleAfterSeconds));

        _launchFiles.SetToolRunning(A.FirstLaunchId, running: true);
        var activeToolRun = Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards).LatestRun!;
        Assert.Equal(tShellBeat, activeToolRun.LastActivityAt);

        _launchFiles.SetToolRunning(A.FirstLaunchId, running: false);
        _launchFiles.MarkOwnerWaiting(A.FirstLaunchId, waiting: true);
        await _h.Fold(EventTypes.LaunchOwnerWaiting, new LaunchOwnerWaiting(A.FirstLaunchId, A.FirstItemId, "question", "Pick option A or B?", "/tmp/result.json"));
        var waitingRun = Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards).LatestRun!;
        Assert.Equal(("waiting", "Pick option A or B?", "waiting"), (waitingRun.Status, waitingRun.WaitingQuestion, waitingRun.Steps![0].Status));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_question_the_agent_was_prompted_past_leaves_the_card_until_it_asks_again()   // GH-5917
    {
        var cardId = BoardCardId.From("crd-answered-1");
        await SeedBoardAndWorkflow(cardId);
        var runId = WorkflowRunId.From("stage-build@1:6");
        const string trigger = """{"kind":"board_binding","payload":{"cardId":"crd-answered-1"}}""";
        var t0 = _h.Slice.Clock.GetUtcNow();
        _ = await _runStore.Insert(new WorkflowRun(runId, _wfId, Revision: 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, t0, EndedAt: null), Token);
        _ = await RecordStep(runId, "bugfix", NodeRunStatus.Running, t0);
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, _wfId, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        await FoldLaunch(A.FirstLaunchId, runId, "bugfix");
        async Task<BoardCardRunSummary> Card() => Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards).LatestRun!;
        Task Asks(string question) => _h.Fold(EventTypes.LaunchOwnerWaiting, new LaunchOwnerWaiting(A.FirstLaunchId, A.FirstItemId, "question", question, "/tmp/result.json"));

        _launchFiles.EndTurn(A.FirstLaunchId, t0);
        _launchFiles.MarkOwnerWaiting(A.FirstLaunchId, waiting: true);
        await Asks("Pick option A or B?");
        Assert.Equal(("waiting", "Pick option A or B?"), ((await Card()).Status, (await Card()).WaitingQuestion));

        // a background task's notice runs a turn: it answers nothing (issue 5956)
        _launchFiles.Prompt(A.FirstLaunchId, t0.AddMinutes(-1));
        _launchFiles.Prompt(A.FirstLaunchId, t0.AddSeconds(30), owner: false);
        Assert.Equal("waiting", (await Card()).Status);

        // the answer reaches the agent (the prompt hook), and the agent ends its turn before the engine reads its result
        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        _launchFiles.Prompt(A.FirstLaunchId, _h.Slice.Clock.GetUtcNow());
        _launchFiles.EndTurn(A.FirstLaunchId, _h.Slice.Clock.GetUtcNow().AddSeconds(5));
        var answered = await Card();
        Assert.Equal(("running", null), (answered.Status, answered.WaitingQuestion));

        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        await Asks("Squash or merge?");
        var again = await Card();
        Assert.Equal(("waiting", "Squash or merge?"), (again.Status, again.WaitingQuestion));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_queued_test_run_shows_the_lock_it_waits_for_while_its_wait_file_is_fresh()
    {
        var cardId = BoardCardId.From("crd-queued-1");
        await SeedBoardAndWorkflow(cardId);
        var runId = WorkflowRunId.From("stage-build@1:5");
        const string trigger = """{"kind":"board_binding","payload":{"cardId":"crd-queued-1"}}""";
        var t0 = _h.Slice.Clock.GetUtcNow();
        _ = await _runStore.Insert(new WorkflowRun(runId, _wfId, Revision: 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, t0, EndedAt: null), Token);
        _ = await RecordStep(runId, "bugfix", NodeRunStatus.Running, t0);
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, _wfId, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        await FoldLaunch(A.FirstLaunchId, runId, "bugfix");
        async Task<BoardCardRunSummary> Card() => Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards).LatestRun!;

        _launchFiles.LockWaits[A.FirstLaunchId] = new LaunchLockWait("qa-stack", t0, _h.Slice.Clock.GetUtcNow());
        var queued = await Card();
        Assert.Equal(("running", new BoardCardLockWait("qa-stack", t0)), (queued.Status, queued.LockWait));

        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));   // nobody rewrote the file: the waiter is gone
        Assert.Null((await Card()).LockWait);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_running_card_says_what_its_step_waits_for_until_the_step_takes_over()
    {
        var runId = await SeedRunningRun("crd-seat-1", 7);
        var since = _h.Slice.Clock.GetUtcNow();

        Seats.Waits(A.FirstLaunchId, runId, CardWaits.Turn);
        var waiting = await OnlyCardRun();
        Seats.Passed(A.FirstLaunchId);

        Assert.Equal(("running", new BoardCardSeatWait(CardWaits.Turn, since)), (waiting.Status, waiting.SeatWait));
        Assert.Null((await OnlyCardRun()).SeatWait);
    }

    private async Task Append<TPayload>(string type, TPayload payload, string key)
    {
        if (_h.Slice.Held.Current is null)
        {
            _ = await _h.Slice.HoldLease();
        }

        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(type, payload, key), _h.Slice.Held.Current!, Token)).Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cards_latest_run_says_how_it_ended_and_a_failed_one_stays_failed()
    {
        var cardId = BoardCardId.From("crd-outcome-1");
        await SeedBoardAndWorkflow(cardId, new GraphNode(NodeId.From("outcome"), "run_outcome", Title: null, []));
        var runId = WorkflowRunId.From("stage-build@1:9");
        const string trigger = """{"kind":"board_binding","payload":{"cardId":"crd-outcome-1"}}""";
        var now = _h.Slice.Clock.GetUtcNow();
        _ = await _runStore.Insert(new WorkflowRun(runId, _wfId, Revision: 1, trigger, WorkflowRunStatus.Failed, Outputs: null, Error: "boom", ItemId: null, now, now), Token);
        _ = await _runStore.RecordNodeRun(new NodeRun(runId, NodeId.From("outcome"), 0, NodeRunStatus.Succeeded, Input: null, """{"kind":"stopped","text":"Nothing was built.","by":"person"}""", Truncated: false, Error: null, Usage: null, StartedAt: now, EndedAt: now), Token);
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, _wfId, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        await _h.Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(runId, "failed", "boom", "owner", WorkflowRunMode.Live));

        var run = await OnlyCardRun();

        Assert.Equal(("failed", new RunOutcome("stopped", "Nothing was built.", "person")), (run.Status, run.Outcome));
        Assert.Contains("\"outcome\":{", System.Text.Encoding.UTF8.GetString(AwJson.Serialize(run, SliceHarness.Json)), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_run_that_did_not_do_the_work_says_whether_the_card_moved_since(bool moved)
    {
        var cardId = BoardCardId.From("crd-moved-1");
        await SeedBoardAndWorkflow(cardId, new GraphNode(NodeId.From("outcome"), "run_outcome", Title: null, []));
        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        var runId = WorkflowRunId.From("stage-build@1:10");
        const string trigger = """{"kind":"board_binding","payload":{"cardId":"crd-moved-1"}}""";
        var now = _h.Slice.Clock.GetUtcNow();
        _ = await _runStore.Insert(new WorkflowRun(runId, _wfId, Revision: 1, trigger, WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, now, now), Token);
        _ = await _runStore.RecordNodeRun(new NodeRun(runId, NodeId.From("outcome"), 0, NodeRunStatus.Succeeded, Input: null, """{"kind":"stopped","text":"Nothing was built.","by":"person"}""", Truncated: false, Error: null, Usage: null, StartedAt: now, EndedAt: now), Token);
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, _wfId, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        await _h.Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(runId, "succeeded", Error: null, "owner", WorkflowRunMode.Live));
        if (moved)
        {
            _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
            await _h.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(cardId, "Todo", Version: 2));
        }

        Assert.Equal(moved, (await OnlyCardRun()).MovedSince);
    }

    private async Task<WorkflowRunId> SeedRunningRun(string cardId, int occurrence)
    {
        await SeedBoardAndWorkflow(BoardCardId.From(cardId));
        var runId = WorkflowRunId.From(string.Create(CultureInfo.InvariantCulture, $"stage-build@1:{occurrence}"));
        var trigger = $$$"""{"kind":"board_binding","payload":{"cardId":"{{{cardId}}}"}}""";
        _ = await _runStore.Insert(new WorkflowRun(runId, _wfId, Revision: 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, _h.Slice.Clock.GetUtcNow(), EndedAt: null), Token);
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, _wfId, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        return runId;
    }

    private async Task<BoardCardRunSummary> OnlyCardRun() =>
        Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards).LatestRun!;

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_whose_ask_owner_step_has_an_open_question_reads_as_waiting_until_it_is_answered()
    {
        var runId = await SeedRunningRun("crd-ask-1", 6);
        var ask = NodeId.From("wait_ci_1");
        _ = await RecordStep(runId, "wait_ci_1", NodeRunStatus.Running, _h.Slice.Clock.GetUtcNow());
        var key = QuestionAsks.Key(EventTypes.WorkflowQuestion, runId, ask);
        await Append(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(runId, ask, "Ship it?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow"), key);

        var waiting = await OnlyCardRun();
        Assert.Equal(("waiting", "Ship it?", ask, "waiting"), (waiting.Status, waiting.WaitingQuestion, waiting.CurrentStepId, waiting.Steps!.Single(s => s.Id == ask).Status));

        await Append(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(runId, ask, "yes", "human"), QuestionAsks.Key(EventTypes.WorkflowAnswered, runId, ask));
        var answered = await OnlyCardRun();
        Assert.Equal(("running", null, "running"), (answered.Status, answered.WaitingQuestion, answered.Steps!.Single(s => s.Id == ask).Status));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_whose_agent_asked_reads_as_waiting_on_that_step_even_while_another_session_runs()
    {
        var runId = await SeedRunningRun("crd-agent-1", 7);
        var asking = NodeId.From("review_2");
        var t0 = _h.Slice.Clock.GetUtcNow();
        _ = await RecordStep(runId, "bugfix", NodeRunStatus.Running, t0);
        _ = await RecordStep(runId, "review_2", NodeRunStatus.Running, t0);
        await FoldLaunch(A.FirstLaunchId, runId, "bugfix");
        await Append(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(runId, asking, "Which branch?", [], Default: null, TimeoutAt: null, "service:workflow"), QuestionAsks.Key(EventTypes.WorkflowQuestion, runId, asking));

        var card = await OnlyCardRun();

        Assert.Equal(("waiting", "Which branch?", asking, "Review PR"), (card.Status, card.WaitingQuestion, card.CurrentStepId, card.CurrentStepTitle));
        Assert.Equal("running", card.Steps!.Single(s => s.Id == NodeId.From("bugfix")).Status);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]    // Done itself started it
    public async Task A_failed_run_of_a_done_card_says_whether_it_started_before_the_card_was_done(bool before)
    {
        await SeedBoardAndWorkflow(BoardCardId.From("crd-gate-1"));
        var moved = new BoardCardMoved(BoardCardId.From("crd-gate-1"), "Done", Version: 2);
        if (!before)
        {
            await _h.Fold(EventTypes.BoardCardMoved, moved);
            _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var runId = WorkflowRunId.From("stage-build@1:8");
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, _wfId, Revision: 1, """{"kind":"board_binding","payload":{"cardId":"crd-gate-1"}}""", "owner", WorkflowRunMode.Live));
        await _h.Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(runId, "failed", "boom", "owner", WorkflowRunMode.Live));
        if (before)
        {
            Assert.False((await OnlyCardRun()).BeforeDone);
            _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
            await _h.Fold(EventTypes.BoardCardMoved, moved);
        }

        Assert.Equal(before, (await OnlyCardRun()).BeforeDone);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Completed_and_failed_runs_preserve_step_counts_and_failed_step_identity()
    {
        var cardId = BoardCardId.From("crd-done-1");
        await SeedBoardAndWorkflow(cardId);
        const string trigger = """{"kind":"board_binding","payload":{"cardId":"crd-done-1"}}""";
        var t0 = _h.Slice.Clock.GetUtcNow();

        var failId = WorkflowRunId.From("stage-build@1:3");
        _ = await _runStore.Insert(new WorkflowRun(failId, _wfId, Revision: 1, trigger, WorkflowRunStatus.Failed, Outputs: null, Error: "SND-GRAPH-133 boom", ItemId: null, t0, t0.AddMinutes(4)), Token);
        _ = await RecordStep(failId, "bugfix", NodeRunStatus.Succeeded, t0, t0.AddMinutes(2));
        _ = await RecordStep(failId, "wait_ci_1", NodeRunStatus.Succeeded, t0.AddMinutes(2), t0.AddMinutes(3));
        _ = await RecordStep(failId, "review_2", NodeRunStatus.Failed, t0.AddMinutes(3), t0.AddMinutes(4), "SND-GRAPH-133 boom");
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(failId, _wfId, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        await _h.Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(failId, "failed", "SND-GRAPH-133 boom", "owner", WorkflowRunMode.Live));

        var failedRun = Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards).LatestRun!;
        Assert.Equal((NodeId.From("review_2"), "Review PR", 2, 3, null, null), (failedRun.CurrentStepId, failedRun.CurrentStepTitle, failedRun.CompletedSteps, failedRun.TotalSteps, failedRun.LastActivityAt, failedRun.StaleAfterSeconds));

        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(10));
        var t1 = _h.Slice.Clock.GetUtcNow();
        var okId = WorkflowRunId.From("stage-build@1:4");
        _ = await _runStore.Insert(new WorkflowRun(okId, _wfId, Revision: 1, trigger, WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, t1, t1.AddMinutes(5)), Token);
        _ = await RecordStep(okId, "bugfix", NodeRunStatus.Succeeded, t1, t1.AddMinutes(2));
        _ = await RecordStep(okId, "wait_ci_1", NodeRunStatus.Succeeded, t1.AddMinutes(2), t1.AddMinutes(3));
        _ = await RecordStep(okId, "review_2", NodeRunStatus.Succeeded, t1.AddMinutes(3), t1.AddMinutes(5));
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(okId, _wfId, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        await _h.Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(okId, "succeeded", Error: null, "owner", WorkflowRunMode.Live));

        var okRun = Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards).LatestRun!;
        Assert.Equal((null, null, 3, 3, null, null), (okRun.CurrentStepId, okRun.CurrentStepTitle, okRun.CompletedSteps, okRun.TotalSteps, okRun.LastActivityAt, okRun.StaleAfterSeconds));
        Assert.Equal([120d, 60d, 120d], okRun.Steps!.Select(static s => s.Seconds));
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
