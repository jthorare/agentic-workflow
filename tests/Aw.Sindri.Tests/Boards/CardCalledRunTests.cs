using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

[Lane(TestLane.Unit)]
public sealed class CardCalledRunTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");

    private const string ParentTrigger = """{"kind":"manual","payload":{"cardId":"crd-1"}}""";
    private const string CalledTrigger = """{"kind":"workflow","parentRun":"team-card@1:1","cardId":"crd-1"}""";
    private const string AgentStartedTrigger = """{"kind":"manual","launchRun":"team-card@1:1","payload":{"cardId":"crd-1"}}""";

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();
    private readonly InMemorySessionSnapshot _snapshot = new();
    private readonly FakeFleetStates _fleet = new();
    private readonly FakeLaunchFiles _launchFiles = new();
    private readonly LaunchLiveness _liveness = new();
    private readonly InMemoryWorkflowRunStore _runStore;
    private readonly InMemoryWorkflowStore _workflowStore;

    public CardCalledRunTests()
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

    private async Task Seed()
    {
        var profile = new SindriProfile(1, "thor", Review: new PrReviewSettings(Login: "thor"));
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "In Progress", "Done"], Repo: null));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-1"), _board, "In Progress", "Radar", IssueKey: null, PrimaryPr: null));
        _ = _facts.With(new ReviewFactsSnapshot([], new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
    }

    private async Task<BoardCardView> Card() => Assert.Single((await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!.Cards);   // why: Seed made the board

    private static WorkflowRunId Run(string name) => WorkflowRunId.From(name);

    private async Task Started(string run, string trigger)
    {
        await _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(Run(run), _workflow, Revision: 1, trigger, "owner", WorkflowRunMode.Live));
        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
    }

    private async Task Finished(string run)
    {
        await _h.Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(Run(run), "succeeded", Error: null, "owner", WorkflowRunMode.Live));
        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
    }

    private Task Launched(string run) =>
        _h.Fold(EventTypes.LaunchStarted, new LaunchStarted(
            A.FirstLaunchId, A.FirstItemId, LaunchMode.Open, AgentId.From("antigravity"), SessionId: null, "sindri ITM-1",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux", "attach"], CatalogSource.Builtin, "hash")
        { Run = run, Node = "build" });

    [Fact]
    public async Task A_called_run_that_ended_before_its_caller_leaves_the_caller_on_the_card()
    {
        await Seed();
        await Started("team-card@1:1", ParentTrigger);
        await Started("build-queue@1:2", CalledTrigger);
        await Finished("build-queue@1:2");
        await Finished("team-card@1:1");

        Assert.Equal(Run("team-card@1:1"), (await Card()).LatestRun?.RunId);
    }

    [Fact]
    public async Task A_called_run_that_ended_leaves_a_running_caller_on_the_card()
    {
        await Seed();
        await Started("team-card@1:1", ParentTrigger);
        await Started("build-queue@1:2", CalledTrigger);
        await Finished("build-queue@1:2");

        Assert.Equal(Run("team-card@1:1"), (await Card()).LatestRun?.RunId);
    }

    [Fact]
    public async Task A_called_run_that_still_works_stays_after_its_caller_ended()
    {
        await Seed();
        await Started("team-card@1:1", ParentTrigger);
        await Started("build-queue@1:2", CalledTrigger);
        await Finished("team-card@1:1");

        Assert.Equal(Run("build-queue@1:2"), (await Card()).LatestRun?.RunId);
    }

    [Fact]
    public async Task A_called_run_that_ends_after_its_caller_stays_on_the_card()
    {
        await Seed();
        await Started("team-card@1:1", ParentTrigger);
        await Started("build-queue@1:2", CalledTrigger);
        await Finished("team-card@1:1");
        await Finished("build-queue@1:2");

        Assert.Equal(Run("build-queue@1:2"), (await Card()).LatestRun?.RunId);
    }

    [Fact]
    public async Task A_run_an_agent_started_stays_the_latest()
    {
        await Seed();
        await Started("team-card@1:1", ParentTrigger);
        await Started("build-queue@1:2", AgentStartedTrigger);
        await Finished("build-queue@1:2");
        await Finished("team-card@1:1");

        Assert.Equal(Run("build-queue@1:2"), (await Card()).LatestRun?.RunId);
    }

    [Fact]
    public async Task An_agent_of_a_called_run_shows_on_the_card()
    {
        await Seed();
        await Started("team-card@1:1", ParentTrigger);
        await Started("build-queue@1:2", CalledTrigger);
        await Launched("build-queue@1:2");

        var latest = (await Card()).LatestRun;
        Assert.Equal(Run("build-queue@1:2"), latest?.RunId);
        Assert.NotNull(latest?.LaunchSession);
    }

    [Fact]
    public async Task A_question_of_a_called_run_shows_on_the_card()
    {
        await Seed();
        await Started("team-card@1:1", ParentTrigger);
        await Started("build-queue@1:2", CalledTrigger);
        await Launched("build-queue@1:2");

        _launchFiles.EndTurn(A.FirstLaunchId, _h.Slice.Clock.GetUtcNow());
        _launchFiles.MarkOwnerWaiting(A.FirstLaunchId, waiting: true);
        await _h.Fold(EventTypes.LaunchOwnerWaiting, new LaunchOwnerWaiting(A.FirstLaunchId, A.FirstItemId, "question", "Pick option A or B?", "/tmp/result.json"));

        var latest = (await Card()).LatestRun;
        Assert.Equal((Run("build-queue@1:2"), "waiting", "Pick option A or B?"), (latest?.RunId, latest?.Status, latest?.WaitingQuestion));
    }

    [Fact]
    public async Task The_agent_of_a_called_run_is_no_second_card()
    {
        await Seed();
        await Started("team-card@1:1", ParentTrigger);
        await Started("build-queue@1:2", CalledTrigger);
        _snapshot.Publish(new SessionSnapshot(
            [
                new ObservedSession(new SessionRef(AgentId.From("antigravity"), SessionId.From("pid-67744-1797717284")), 67744, 1, SessionState.Unknown, StateSource.None, KnownInstants.Epoch)
                {
                    Cwd = "/work/agentic-workflow/.claude/worktrees/wf-build-queue-1-2-work",
                },
            ],
            [], [], KnownInstants.Epoch));

        var composed = (await Service().Handle(new GetBoardsRequest(_board.Value), Token)).Value.Board!;
        Assert.Null(composed.SessionOnly);
    }

    [Fact]
    public async Task A_called_run_whose_caller_is_not_on_the_card_stays()
    {
        await Seed();
        await Started("build-queue@1:2", """{"kind":"workflow","parentRun":"other@1:9","cardId":"crd-1"}""");
        await Finished("build-queue@1:2");

        Assert.Equal(Run("build-queue@1:2"), (await Card()).LatestRun?.RunId);
    }

    [Fact]
    public async Task An_ended_called_runs_agent_still_counts()
    {
        await Seed();
        await Started("team-card@1:1", ParentTrigger);
        await Started("build-queue@1:2", CalledTrigger);
        await Launched("build-queue@1:2");
        await _h.Fold(EventTypes.SessionEnded, new SessionEnded(A.FirstLaunchId, SessionEndReason.Exit, 0));
        await Finished("build-queue@1:2");
        await Finished("team-card@1:1");

        var card = await Card();
        Assert.Equal((Run("team-card@1:1"), true), (card.LatestRun?.RunId, card.HadAgent));
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
