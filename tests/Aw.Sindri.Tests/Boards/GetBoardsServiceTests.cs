using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>'sindri board list|show' (boards spec D14): the list from the boards view, one board composed with the open PRs, SND-BOARD-404 for an id nobody has, and a read with no caller refused.</summary>
public sealed class GetBoardsServiceTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();
    private readonly InMemorySessionSnapshot _snapshot = new();
    private readonly FakeFleetStates _fleet = new();
    private readonly FakeLaunchFiles _launchFiles = new();
    private readonly FakeOpenPrIndex _pulls = new();
    private readonly FakeBoardSubtaskReader _subtasks = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GetBoardsService Service(bool caller = true, CallerContext? who = null) => new(
        _h.Views, new BoardReading(_h.Views, new OpenPrBoardComposer(_h.Views, new BoardPullReads(_facts, _pulls), new NoSummaries(), _h.Slice.Profiles, _h.Slice.Clock, new BoardLiveSources(_fleet, _snapshot)), new CardStatuses(_snapshot, _h.Slice.Clock), _launchFiles, subtasks: new CardSubtasks(_h.Views, _subtasks)),
        new DefaultBoards(new BoardRepos(_h.Slice.Profiles, new FakeRepoScanTree(), _h.Slice.Clock, new DefaultBoardsSeen()), new BoardWriter(_h.Slice.Store, _h.Slice.Held, _h.Slice.Events), _h.Progress, new DefaultBoardsSeen()), _h.Progress,
        new FixedCallerContextAccessor(who ?? (caller ? A.Caller().Human().Build() : null)));

    private async Task Board()
    {
        var profile = new SindriProfile(1, "thor", Review: new PrReviewSettings(Login: "thor"));
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "In Review", "Done"], Repo: null));
        _h.Slice.Clock.Advance(TimeSpan.FromHours(30));   // the PR is idle past the default 24 h, so the radar counts it
        _ = _facts.With(new ReviewFactsSnapshot([BoardPulls.Open(7)], new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_id_it_lists_the_boards_and_composes_none()
    {
        await Board();

        var read = await Service().Handle(new GetBoardsRequest(), Token);

        Assert.True(read.IsSuccess);
        Assert.Equal("Work", Assert.Single(read.Value.Boards).Name);
        Assert.Null(read.Value.Board);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("acme/app", true)]
    [InlineData("acme/other", false)]
    public async Task The_board_offers_to_read_its_repo_when_nothing_reads_it(string unread, bool offered)
    {
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(BoardId.From("brd-2"), "App", ["Backlog"], "Acme/app"));
        _ = _facts.With(new ReviewFactsSnapshot([], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])) { Unread = [unread] });

        var read = await Service().Handle(new GetBoardsRequest("brd-2"), Token);

        Assert.Equal(offered ? "Acme/app" : null, read.Value.Board!.ReadPulls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_board_read_counts_a_parent_cards_subtasks()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-1"), _board, "Todo", "Refunds", IssueKey: "ENG-1", PrimaryPr: null));
        _ = _subtasks.With(new IssueSubtask("ENG-1", "ENG-2", "Refund button", "completed", "Done"));

        var read = await Service().Handle(new GetBoardsRequest("brd-1"), Token);

        Assert.Equal(1, Assert.Single(read.Value.Board!.Cards).Subtasks?.Total);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_an_id_it_composes_the_board_with_its_open_pr_as_a_pr_only_card()
    {
        await Board();

        var read = await Service().Handle(new GetBoardsRequest("brd-1"), Token);

        var composed = read.Value.Board;
        Assert.NotNull(composed);
        _ = Assert.Single(composed.PrOnly);
        Assert.Equal(1, composed.LeftBehind);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_lists_the_open_decisions_that_wait_for_it_and_drops_an_answered_one()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-1"), _board, "Todo", "Ship it", IssueKey: null, PrimaryPr: null));
        var id = HomeRowId.From("need:meta:default/q7");
        var decision = new HomeDecision("meta:default/q7", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: HomeRowId.From("card:crd-1"));
        await _h.Fold(EventTypes.HomeRowRaised, new HomeRowRaised(HomeRowSamples.Row(id.Value) with { Decision = decision }, []));

        var open = await Service().Handle(new GetBoardsRequest("brd-1"), Token);
        await _h.Fold(EventTypes.HomeRowDone, new HomeRowDone(id, 2, At: null));
        var answered = await Service().Handle(new GetBoardsRequest("brd-1"), Token);

        Assert.Equal([id], Assert.Single(open.Value.Board!.Cards).Decisions!);   // why: the board exists and its one card has a decision
        Assert.Null(Assert.Single(answered.Value.Board!.Cards).Decisions);   // why: as above
    }

    // why: the panel shows the first one, and a snoozed one the owner put off must not stand before an open one
    [Fact, Trait("Lane", "unit")]
    public async Task An_open_decision_comes_before_a_snoozed_one()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-1"), _board, "Todo", "Ship it", IssueKey: null, PrimaryPr: null));
        var card = HomeRowId.From("card:crd-1");
        var (later, now) = (HomeRowId.From("need:meta:default/a"), HomeRowId.From("need:meta:default/b"));
        await _h.Fold(EventTypes.HomeRowRaised, new HomeRowRaised(HomeRowSamples.Row(later.Value) with { State = HomeState.Snoozed, Decision = new HomeDecision("meta:default/a", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: card) }, []));
        await _h.Fold(EventTypes.HomeRowRaised, new HomeRowRaised(HomeRowSamples.Row(now.Value) with { Decision = new HomeDecision("meta:default/b", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: card) }, []));

        var read = await Service().Handle(new GetBoardsRequest("brd-1"), Token);

        Assert.Equal([now, later], Assert.Single(read.Value.Board!.Cards).Decisions!);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_reading_a_board_sees_only_its_own_repos_decisions_and_no_repoless_ones()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-1"), _board, "Todo", "Ship it", IssueKey: null, PrimaryPr: null));
        var card = HomeRowId.From("card:crd-1");
        var ownId = HomeRowId.From("need:meta:default/own");
        var otherId = HomeRowId.From("need:meta:default/other");
        var dmId = HomeRowId.From("need:dm:slack/1");
        await _h.Fold(EventTypes.HomeRowRaised, new HomeRowRaised(HomeRowSamples.Row(ownId.Value) with { Repo = RepoName.From("demo"), Decision = new HomeDecision("meta:default/own", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: card) }, []));
        await _h.Fold(EventTypes.HomeRowRaised, new HomeRowRaised(HomeRowSamples.Row(otherId.Value) with { Repo = RepoName.From("other"), Decision = new HomeDecision("meta:default/other", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: card) }, []));
        await _h.Fold(EventTypes.HomeRowRaised, new HomeRowRaised(HomeRowSamples.Row(dmId.Value) with { Kind = HomeKind.Dm, Repo = null, Decision = new HomeDecision("dm:slack/1", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: card) }, []));

        var session = await Service(who: A.Caller().Session().InRepo("demo").Build()).Handle(new GetBoardsRequest("brd-1"), Token);

        Assert.Equal([ownId], Assert.Single(session.Value.Board!.Cards).Decisions!);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_board_nobody_has_is_SND_BOARD_404_and_a_bad_id_is_invalid_input()
    {
        await Board();

        Assert.Equal(SindriErrors.BoardNotFound.Code, (await Service().Handle(new GetBoardsRequest("nope"), Token)).Error.Code);
        Assert.Equal(SindriErrors.InvalidInput.Code, (await Service().Handle(new GetBoardsRequest("a..b"), Token)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_with_no_caller_is_refused()
    {
        var read = await Service(caller: false).Handle(new GetBoardsRequest(), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, read.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Each_card_and_open_pr_says_its_status()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-old"), _board, "Todo", "Old session", IssueKey: null, PrimaryPr: null));
        await _h.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From("sess-ended"), ProjectId: null, IssueKey: null, PrimaryPr: null, BoardCardId.From("crd-old")));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-ask"), _board, "Todo", "Asks", IssueKey: null, PrimaryPr: null));
        await _h.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From("sess-asks"), ProjectId: null, IssueKey: null, PrimaryPr: null, BoardCardId.From("crd-ask")));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-merged"), _board, "Done", "Merged", IssueKey: null, PrimaryPr: "jthorare/agentic-workflow#5"));
        _ = _pulls.Answer(("jthorare/agentic-workflow#5", true));
        _snapshot.Publish(new SessionSnapshot(
            [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("sess-asks")), 1, 1, SessionState.Asking, StateSource.Record, _h.Slice.Clock.GetUtcNow())],
            [], [], _h.Slice.Clock.GetUtcNow()));

        var board = (await Service().Handle(new GetBoardsRequest("brd-1"), Token)).Value.Board!;

        Assert.Equal(
            ["crd-ask:NeedsYou", "crd-merged:Merged", "crd-old:Idle"],
            board.Cards.Select(static c => $"{c.Card.Id.Value}:{c.Status!.Word}").Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(CardStatusWord.Idle, Assert.Single(board.PrOnly).Status!.Word);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_linked_sessions_GetBoardsService_skips_reading_fleet_state_files()
    {
        await Board();
        _snapshot.Publish(new SessionSnapshot([], [], [], KnownInstants.Epoch));

        var read = await Service().Handle(new GetBoardsRequest("brd-1"), Token);

        Assert.True(read.IsSuccess);
        Assert.Equal(0, _fleet.ReadCalls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task GetBoardsService_enforces_rex_block_liveness_and_fleet_error_guards()
    {
        await Board();
        var card = BoardCardId.From("crd-1");
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(card, _board, "In Progress", "Work", IssueKey: null, PrimaryPr: null));
        await _h.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From("sess-live"), ProjectId: null, IssueKey: null, PrimaryPr: null, card));
        await _h.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From("sess-ended"), ProjectId: null, IssueKey: null, PrimaryPr: null, card));
        await _h.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From("sess-dead"), ProjectId: null, IssueKey: null, PrimaryPr: null, card));
        _ = _fleet
            .With(FleetFile("sess-live", "blk-live", HookState.Running))
            .With(FleetFile("sess-ended", "blk-ended", HookState.Ended))
            .With(FleetFile("sess-dead", "blk-dead", HookState.Running));

        // Guard 1: before first collector pass (null snapshot) -> empty rexBlocks, never fails
        var beforeSnapshot = await Service().Handle(new GetBoardsRequest("brd-1"), Token);
        Assert.Empty(Assert.Single(beforeSnapshot.Value.Board!.Cards).RexBlocks);

        // Guard 2: collector sees only sess-live and sess-ended -> Ended and non-live sessions are excluded
        _snapshot.Publish(new SessionSnapshot(
            [
                new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("sess-live")), 1, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch),
                new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("sess-ended")), 2, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch),
            ],
            [], [], KnownInstants.Epoch));
        var live = await Service().Handle(new GetBoardsRequest("brd-1"), Token);
        Assert.Equal(["blk-live"], Assert.Single(live.Value.Board!.Cards).RexBlocks);

        // Guard 3: fleet.Read returns an error -> empty rexBlocks, board read still succeeds
        _ = _fleet.Fail(SindriErrors.ServiceFailed.With("fleet dir unreadable"));
        var onError = await Service().Handle(new GetBoardsRequest("brd-1"), Token);
        Assert.True(onError.IsSuccess);
        Assert.Empty(Assert.Single(onError.Value.Board!.Cards).RexBlocks);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_surfaces_its_latest_live_workflow_run_and_skips_test_runs()
    {
        await Board();
        var card = BoardCardId.From("crd-run-1");
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(card, _board, "To Do", "Ship workflow status", IssueKey: null, PrimaryPr: null));
        var wfId = Core.Graph.Ids.WorkflowId.From("WF-00000000000000000000000000000001");
        var trigger = """{"kind":"board_binding","payload":{"cardId":"crd-run-1"}}""";

        // No run yet -> LatestRun is null
        var before = await Service().Handle(new GetBoardsRequest("brd-1"), Token);
        Assert.Null(Assert.Single(before.Value.Board!.Cards).LatestRun);

        // Failed live run surfaces with slug, status, and error
        var failedId = Core.Graph.Ids.WorkflowRunId.From("stage-todo-design@1:1");
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(failedId, wfId, Revision: 1, trigger, "owner", Core.Graph.Runs.WorkflowRunMode.Live));
        await _h.Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(failedId, "failed", "SND-GRAPH-133 missing title", "owner", Core.Graph.Runs.WorkflowRunMode.Live));

        // Newer test run must be ignored
        var testId = Core.Graph.Ids.WorkflowRunId.From("stage-todo-design@1:1000000001");
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(testId, wfId, Revision: 1, trigger, "owner", Core.Graph.Runs.WorkflowRunMode.Test));

        var failed = await Service().Handle(new GetBoardsRequest("brd-1"), Token);
        var failedRun = Assert.Single(failed.Value.Board!.Cards).LatestRun;
        Assert.NotNull(failedRun);
        Assert.Equal((failedId, "stage-todo-design", "failed", "SND-GRAPH-133 missing title"), (failedRun.RunId, failedRun.Workflow, failedRun.Status, failedRun.Error));

        // Active running run supersedes the earlier failed run
        var runningId = Core.Graph.Ids.WorkflowRunId.From("stage-todo-design@1:2");
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runningId, wfId, Revision: 1, trigger, "owner", Core.Graph.Runs.WorkflowRunMode.Live));
        var running = await Service().Handle(new GetBoardsRequest("brd-1"), Token);
        var runningRun = Assert.Single(running.Value.Board!.Cards).LatestRun;
        Assert.NotNull(runningRun);
        Assert.Equal((runningId, "stage-todo-design", "running", null), (runningRun.RunId, runningRun.Workflow, runningRun.Status, runningRun.Error));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_attaches_its_live_workflow_launch_session_and_surfaces_owner_waiting_prompt()
    {
        await Board();
        var card = BoardCardId.From("crd-wait-1");
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(card, _board, "To Do", "Fix Healthy descender", IssueKey: "GH-5430", PrimaryPr: null));
        var wfId = Core.Graph.Ids.WorkflowId.From("WF-00000000000000000000000000000002");
        var runId = Core.Graph.Ids.WorkflowRunId.From("stage-todo-design@3:1");
        var trigger = """{"kind":"board_binding","payload":{"cardId":"crd-wait-1"}}""";
        var launchId = A.FirstLaunchId;
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, wfId, Revision: 3, trigger, "owner", Core.Graph.Runs.WorkflowRunMode.Live));
        await _h.Fold(EventTypes.LaunchStarted, new LaunchStarted(
            launchId, A.FirstItemId, LaunchMode.Open, AgentId.From("antigravity"), SessionId: null, "sindri ITM-1",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux", "-L", "sindri-launch", "attach", "-t", LaunchSessionName.For(launchId)],
            CatalogSource.Builtin, "hash")
        { Run = runId.Value, Node = "interview" });

        // Running turn: live launch session is attached to card.Sessions and LatestRun.LaunchSession
        var runningCard = Assert.Single((await Service().Handle(new GetBoardsRequest("brd-1"), Token)).Value.Board!.Cards);
        var expectedSession = "antigravity/" + LaunchSessionName.For(launchId);
        Assert.Equal(expectedSession, Assert.Single(runningCard.Sessions));
        Assert.Equal(("running", expectedSession, null), (runningCard.LatestRun?.Status, runningCard.LatestRun?.LaunchSession, runningCard.LatestRun?.WaitingQuestion));

        // Turn ends with owner-waiting question: status becomes "waiting" with the question text
        await _h.Fold(EventTypes.LaunchOwnerWaiting, new LaunchOwnerWaiting(launchId, A.FirstItemId, "question", "Should we increase LineHeight to 52?", "/tmp/result.json"));
        _launchFiles.MarkOwnerWaiting(launchId, waiting: true);
        _launchFiles.EndTurn(launchId, KnownInstants.Epoch);

        var waitingCard = Assert.Single((await Service().Handle(new GetBoardsRequest("brd-1"), Token)).Value.Board!.Cards);
        Assert.Equal(("waiting", expectedSession, "Should we increase LineHeight to 52?"),
            (waitingCard.LatestRun?.Status, waitingCard.LatestRun?.LaunchSession, waitingCard.LatestRun?.WaitingQuestion));
        var wire = AwJson.Serialize(waitingCard.LatestRun!, SliceHarness.Json);
        Assert.DoesNotContain("\"error\"", System.Text.Encoding.UTF8.GetString(wire), StringComparison.Ordinal);
        Assert.Equal(waitingCard.LatestRun, AwJson.Deserialize<BoardCardRunSummary>(wire, SliceHarness.Json).Value);

        // Owner replies -> PreInvocation clears .turn-ended -> card returns to "running" without the old prompt
        _launchFiles.StartTurn(launchId);
        var resumedCard = Assert.Single((await Service().Handle(new GetBoardsRequest("brd-1"), Token)).Value.Board!.Cards);
        Assert.Equal(("running", expectedSession, null),
            (resumedCard.LatestRun?.Status, resumedCard.LatestRun?.LaunchSession, resumedCard.LatestRun?.WaitingQuestion));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Active_workflow_run_suppresses_duplicate_sessionOnly_ghost_card_for_its_worktree()
    {
        await Board();
        var card = BoardCardId.From("crd-ghost-1");
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(card, _board, "To Do", "#5430 Fix Healthy clip", IssueKey: "GH-5430", PrimaryPr: null));
        var wfId = Core.Graph.Ids.WorkflowId.From("WF-00000000000000000000000000000003");
        var runId = Core.Graph.Ids.WorkflowRunId.From("stage-todo-design@3:458548362");
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(runId, wfId, Revision: 3, """{"kind":"board_binding","payload":{"cardId":"crd-ghost-1"}}""", "owner", Core.Graph.Runs.WorkflowRunMode.Live));
        _snapshot.Publish(new SessionSnapshot(
            [
                new ObservedSession(new SessionRef(AgentId.From("antigravity"), SessionId.From("pid-67744-1797717284")), 67744, 1, SessionState.Unknown, StateSource.None, KnownInstants.Epoch)
                {
                    Cwd = "/work/agentic-workflow/.claude/worktrees/wf-stage-todo-design-3-458548362-interview",
                },
            ],
            [], [], KnownInstants.Epoch));

        var composed = (await Service().Handle(new GetBoardsRequest("brd-1"), Token)).Value.Board!;
        Assert.Null(composed.SessionOnly);
    }

    private static FleetStateFile FleetFile(string session, string block, HookState state) =>
        new(AgentId.From("claude-code"), SessionId.From(session), state, KnownInstants.Epoch)
        {
            Env = new Dictionary<string, string>(StringComparer.Ordinal) { ["REX_BLOCK"] = block },
        };

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>> ReadMany(IReadOnlyDictionary<ReviewPullRef, string> heads, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>(new Dictionary<ReviewPullRef, ReviewSummary>()));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
