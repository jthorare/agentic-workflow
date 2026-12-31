using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.WipQueue;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The status of a card as the reads serve it: the single read and the board read say the same, and neither needs more than the card to answer.</summary>
[Lane(TestLane.Unit)]
public sealed class CardStatusReadTests
{
    private const string Repo = "jthorare/agentic-workflow";

    private static readonly BoardId _board = BoardId.From("brd-status");
    private static readonly BoardCardId _card = BoardCardId.From("crd-status");
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000006290");
    private static readonly WorkflowRunId _run = WorkflowRunId.From("build@1:1");

    private readonly FakeReviewFacts _facts = new();
    private readonly FakeOpenPrIndex _pulls = new();
    private readonly InMemorySessionSnapshot _snapshot = new();
    private readonly FakeLaunchFiles _files = new();
    private BoardCardsHarness _h = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => _h.Boards.Slice.Clock.GetUtcNow();

    [Fact]
    public async Task A_card_that_waits_for_an_agent_slot_says_its_place_on_the_board()
    {
        await Start();
        using var queue = new AgentWipQueue(_h.Boards.Slice.Clock);
        var row = (await _h.Boards.Views.Views.Get<BoardCardRow>(ViewNames.BoardCards, _card.Value, Token)).Value!;
        _ = queue.Ask(row, limit: null, since: null);
        queue.Hold(_card, AgentWipStop.Host);

        var status = await OnTheBoard(queue);

        Assert.Equal((CardStatusWord.Waiting, "Queued (slot 1 of 1)", (DateTimeOffset?)Now), (status!.Word, status.Line, status.Since));
    }

    private BoardReading Reading(AgentWipQueue? queue = null)
    {
        var views = _h.Boards.Views.Views;
        var composer = new OpenPrBoardComposer(views, new BoardPullReads(_facts, _pulls), new NoSummaries(), _h.Boards.Slice.Profiles, _h.Boards.Slice.Clock, new BoardLiveSources(new FakeFleetStates(), _snapshot));
        var progress = new CardRunProgressReader(
            new LaunchLiveness(), _runs, _workflows, _h.Boards.Slice.Clock, new QuestionAsks(views, _h.Boards.Slice.Store, _h.Boards.Slice.Events));
        return new BoardReading(views, composer, new CardStatuses(_snapshot, _h.Boards.Slice.Clock, queue), _files, progress);
    }

    private InMemoryWorkflowRunStore _runs = null!;
    private InMemoryWorkflowStore _workflows = null!;

    private async Task Start(string column = "In Progress", string? issue = null, string? pr = null, IReadOnlyList<string>? columns = null)
    {
        _h = await BoardCardsHarness.Start();
        _runs = new InMemoryWorkflowRunStore(_h.Boards.Slice.Clock);
        _workflows = new InMemoryWorkflowStore(_h.Boards.Slice.Clock);
        Open();
        await Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", columns ?? ["To Do", "In Progress", "Done"], Repo: null));
        await Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, column, "Ship it", issue, pr));
    }

    private Task Fold<T>(string type, T payload) => _h.Boards.Views.Fold(type, payload);

    private void Open(params ReviewPull[] pulls) =>
        _ = _facts.With(new ReviewFactsSnapshot(pulls, new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

    private Task Link(string session, string? pr = null) =>
        Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From(session), ProjectId: null, IssueKey: null, pr, pr is null ? _card : null));

    private void Observe(string session, SessionState state, DateTimeOffset since, string? cwd = null) => _snapshot.Publish(new SessionSnapshot(
        [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(session)), 1, 1, state, StateSource.Record, since) { Repo = RepoName.From("agentic-workflow"), Cwd = cwd }],
        [], [], Now));

    private void ObserveLaunch(string session, LaunchId launch) => _snapshot.Publish(new SessionSnapshot(
        [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(session)), 1, 1, SessionState.Idle, StateSource.Record, Now) { Repo = RepoName.From("agentic-workflow"), LaunchId = launch }],
        [], [], Now));

    private Task Decision() => Fold(EventTypes.HomeRowRaised, new HomeRowRaised(
        HomeRowSamples.Row("need:meta:default/q1") with { Decision = new HomeDecision("meta:default/q1", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: HomeRowId.From("card:" + _card.Value)) }, []));

    private async Task Run(WorkflowRunStatus status, string node, NodeRunStatus step)
    {
        var spec = new GraphSpec(
            Version: 1, Name: "Build", Description: null, Concurrency: null, Resources: null,
            Nodes:
            [
                new GraphNode(NodeId.From("start"), "manual", Title: null, []),
                new GraphNode(NodeId.From("build"), "run_skill", Title: "Build", new JsonObject { ["skill"] = "build" }),
                new GraphNode(NodeId.From("wait_ci"), "pr_wait", Title: "Wait for checks", []),
                new GraphNode(NodeId.From("sleep"), "wait", Title: "Sleep", new JsonObject { ["duration"] = "1h" }),
            ],
            Edges: [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("build"))]);
        Assert.True((await _workflows.Create(_workflow, WorkflowSlug.From("build"), spec, "owner", Token)).IsSuccess);
        var trigger = $$$"""{"kind":"board_binding","payload":{"cardId":"{{{_card.Value}}}"}}""";
        var ended = status is WorkflowRunStatus.Running ? (DateTimeOffset?)null : Now;
        _ = await _runs.Insert(new WorkflowRun(_run, _workflow, Revision: 1, trigger, status, Outputs: null, Error: null, ItemId: null, Now, ended), Token);
        _ = await _runs.RecordNodeRun(new NodeRun(_run, NodeId.From(node), 0, step, Input: null, Output: null, Truncated: false, Error: null, Usage: null, StartedAt: Now, EndedAt: ended), Token);
        await Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(_run, _workflow, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        if (ended is not null)
        {
            await Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(_run, RunWords.Of(status), Error: null, "owner", WorkflowRunMode.Live));
        }
    }

    // why: a run that waits for its turn has started nothing, so no event tells of it: the card has to read it from the run store
    private async Task Waits(string id)
    {
        var trigger = $$$"""{"kind":"board_binding","payload":{"cardId":"{{{_card.Value}}}"}}""";
        _ = await _runs.Insert(new WorkflowRun(WorkflowRunId.From(id), _workflow, Revision: 1, trigger, WorkflowRunStatus.Queued, Outputs: null, Error: null, ItemId: null, Now, EndedAt: null), Token);
    }

    [Fact]
    public async Task A_card_whose_run_waits_for_its_turn_says_so()
    {
        await Start();
        await Waits("build@1:2");

        var status = await OnTheBoard();

        Assert.Equal((CardStatusWord.Waiting, "Waiting for its turn: the workflow is working on another card"), (status!.Word, status.Line));
        Assert.Equal(status.Line, (await Alone())!.Line);
    }

    [Fact]
    public async Task A_working_run_is_shown_before_a_waiting_one()
    {
        await Start();
        await Run(WorkflowRunStatus.Running, "build", NodeRunStatus.Running);
        await Waits("build@1:2");

        Assert.Equal(CardStatusWord.Running, (await OnTheBoard())!.Word);
    }

    private async Task<CardStatus?> OnTheBoard(AgentWipQueue? queue = null)
    {
        using var human = _h.Boards.Human();
        var read = await Reading(queue).Read(_board, _h.Boards.Slice.Callers.Current!, Token);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
        return read.Value!.Cards.FirstOrDefault(c => c.Card.Id == _card)?.Status;
    }

    [Fact]
    public async Task A_seat_that_cannot_be_read_leaves_the_card_readable()
    {
        await Start();

        var read = await Read(new NoCardSeat());

        Assert.Null(read.Agent);
        Assert.Equal(_card, read.Card.Id);
    }

    private async Task<CardStatus?> Alone() => (await Read(new NoCardSeat())).Status;

    private async Task<GetBoardCardResponse> Read(ICardSeats seats)
    {
        var views = _h.Boards.Views.Views;
        var none = new NoCardReplies();
        var targets = new CardReplyTargets(views, _runs, _h.Boards.Slice.Store, _h.Boards.Slice.Events, none, new FakeLaunchFiles());
        var service = new GetBoardCardService(_h.Cards(), _h.Boards.Views.Progress, _h.Boards.Slice.Callers, new CardReplyReader(new BoardReplyHistory(views), none, targets, views, new NothingSaid(), new NoWakes()), Reading(), new CardExtras(seats, new CardReplyServiceTests.SaidBrief(), NullLogger<CardExtras>.Instance));
        using var human = _h.Boards.Human();
        var read = await service.Handle(new GetBoardCardRequest(_card.Value), Token);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
        return read.Value;
    }

    [Theory]
    [InlineData("hands-off", CardStatusWord.HandsOff)]
    [InlineData("asking-session", CardStatusWord.NeedsYou)]
    [InlineData("decision", CardStatusWord.NeedsYou)]
    [InlineData("working-session", CardStatusWord.Running)]
    [InlineData("live-run", CardStatusWord.Running)]
    [InlineData("parked-on-checks", CardStatusWord.Waiting)]
    [InlineData("parked-on-timer", CardStatusWord.Waiting)]
    [InlineData("shipped", CardStatusWord.Shipped)]
    [InlineData("merged", CardStatusWord.Merged)]
    [InlineData("done", CardStatusWord.Done)]
    [InlineData("stopped", CardStatusWord.Stopped)]
    [InlineData("idle-after-a-run", CardStatusWord.Idle)]
    [InlineData("idle", CardStatusWord.Idle)]
    [InlineData("session-on-an-unbound-pr", CardStatusWord.Idle)]
    public async Task The_single_read_and_the_board_read_give_a_card_the_same_status(string row, CardStatusWord word)
    {
        switch (row)
        {
            case "shipped":
                await Start("Shipped", columns: ["To Do", "Done", "Shipped"]);
                break;
            case "merged":
                await Start("Done", pr: Repo + "#5");
                _ = _pulls.Answer((Repo + "#5", true));
                break;
            case "done":
                await Start("Done");
                break;
            case "session-on-an-unbound-pr":
                await Start(issue: "GH-12");
                Open(BoardPulls.Open(9));
                await Link("ses-1", Repo + "#9");
                Observe("ses-1", SessionState.Asking, Now, "/w/agentic-workflow/gh-12-export");
                break;
            default:
                await Start();
                await Arrange(row);
                break;
        }

        var board = await OnTheBoard();

        Assert.Equal(word, board!.Word);
        Assert.Equal(board, await Alone());
    }

    private async Task Arrange(string row)
    {
        switch (row)
        {
            case "hands-off":
                await Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(_card, HandsOff: true, Version: 2));
                break;
            case "asking-session":
                await Link("ses-1");
                Observe("ses-1", SessionState.Asking, Now);
                break;
            case "decision":
                await Decision();
                break;
            case "working-session":
                await Link("ses-1");
                Observe("ses-1", SessionState.Running, Now);
                break;
            default:
                await ArrangeRun(row);
                break;
        }
    }

    private async Task ArrangeRun(string row)
    {
        switch (row)
        {
            case "live-run":
                await Run(WorkflowRunStatus.Running, "build", NodeRunStatus.Running);
                break;
            case "parked-on-checks":
                await Run(WorkflowRunStatus.Running, "wait_ci", NodeRunStatus.Running);
                break;
            case "parked-on-timer":
                await Run(WorkflowRunStatus.Running, "sleep", NodeRunStatus.Running);
                break;
            case "stopped":
                await Run(WorkflowRunStatus.Failed, "build", NodeRunStatus.Failed);
                break;
            case "idle-after-a-run":
                await Run(WorkflowRunStatus.Succeeded, "build", NodeRunStatus.Succeeded);
                break;
            default:
                Assert.Equal("idle", row);   // a card nothing happened to
                break;
        }
    }

    [Fact]
    public async Task A_card_its_assignment_no_longer_shows_still_reads_as_running_while_its_run_works()
    {
        await Start();
        await Fold(EventTypes.BoardAssigneeSet, new BoardAssigneeSet(_board, new BoardAssignee("acme", "viewer-1", "ACM")));
        await Fold(EventTypes.BoardAssigneeSynced, new BoardAssigneeSynced(_board, [], Snapshot: 1));
        await Run(WorkflowRunStatus.Running, "build", NodeRunStatus.Running);

        Assert.Null(await OnTheBoard());
        Assert.Equal(CardStatusWord.Running, (await Alone())!.Word);
    }

    [Fact]
    public async Task The_card_read_answers_without_a_status_when_the_pull_requests_cannot_be_read()
    {
        await Start();
        _ = _facts.Failing(SindriErrors.ServiceFailed.With("the context store is busy"));

        Assert.Null(await Alone());
    }

    [Fact]
    public async Task A_failed_read_of_closed_pull_requests_leaves_the_card_done_and_the_board_readable()
    {
        await Start("Done", pr: Repo + "#5");
        _ = _pulls.Fail(SindriErrors.ServiceFailed.With("the context store is busy"));

        Assert.Equal(CardStatusWord.Done, (await OnTheBoard())!.Word);
        Assert.Equal(CardStatusWord.Done, (await Alone())!.Word);
    }

    [Theory]
    [InlineData("asking-session", SessionState.Asking)]
    [InlineData("working-session", SessionState.Running)]
    public async Task A_status_a_session_decides_counts_from_when_the_session_began(string row, SessionState state)
    {
        await Start();
        var began = Now.AddMinutes(-7);
        _h.Boards.Slice.Clock.Advance(TimeSpan.FromDays(3));
        await Link("ses-1");
        Observe("ses-1", state, began);

        var status = await OnTheBoard();

        Assert.Equal((row, (DateTimeOffset?)began), (row, status!.Since));
    }

    // what the Stop hook leaves when a turn ends with background work, then each way it can end
    [Theory]
    [InlineData("works", CardStatusWord.Running)]
    [InlineData("work-ended", CardStatusWord.Idle)]
    [InlineData("agent-ended", CardStatusWord.Idle)]
    [InlineData("in-a-turn", CardStatusWord.Idle)]
    [InlineData("no-hooks", CardStatusWord.Idle)]
    public async Task A_card_says_that_its_agents_background_work_runs_while_it_does(string row, CardStatusWord word)
    {
        await Start();
        await Link("ses-1");
        var launch = A.FirstLaunchId;
        var began = Now.AddMinutes(-20);
        ObserveLaunch("ses-1", launch);
        if (row != "no-hooks")
        {
            _files.EndTurn(launch, began);
            _files.Wait(launch, began);
            _files.SetBackgroundRunning(launch, running: row != "work-ended");
        }

        if (row == "agent-ended")
        {
            _snapshot.Publish(new SessionSnapshot([], [], [], Now));
        }

        if (row == "in-a-turn")
        {
            _files.StartTurn(launch);
        }

        var status = await OnTheBoard();

        Assert.Equal((row, word, word == CardStatusWord.Running ? began : null), (row, status!.Word, status.Since));
    }

    [Fact]
    public async Task A_decision_counts_from_when_it_was_asked()
    {
        await Start();
        await Decision();

        Assert.Equal((DateTimeOffset?)HomeRowSamples.Since, (await OnTheBoard())!.Since);
    }

    [Fact]
    public async Task A_card_where_nothing_began_says_no_time()
    {
        await Start();

        Assert.Null((await OnTheBoard())!.Since);
    }

    // The terminal reads the server's own record back, and there a field that is left out is an error.
    [Fact]
    public async Task A_status_without_a_time_can_be_read_back_by_the_terminal()
    {
        await Start();
        var status = await OnTheBoard();

        var read = AwJson.Deserialize<CardStatus>(JsonSerializer.SerializeToUtf8Bytes(status, SliceHarness.Json), SliceHarness.Json);

        Assert.True(read.IsSuccess);
        Assert.Equal(status, read.Value);
    }

    [Fact]
    public async Task An_archived_card_in_the_last_column_reads_done_like_a_card_on_the_board()
    {
        await Start("Released", columns: ["To Do", "Released"]);
        var before = await Alone();
        await Fold(EventTypes.BoardCardArchiveSet, new BoardCardArchiveSet(_card, Archived: true, Version: 2));

        Assert.Equal((CardStatusWord.Done, CardStatusWord.Done), (before!.Word, (await Alone())!.Word));
    }

    private sealed class NothingSaid : IAgentLastMessage
    {
        public ValueTask<string?> Of(string agentSession, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
