using System.Text;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Issue 6340: a card remembers that one of its workflow runs started an agent after the run ended, and never says so of a run that started none.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardPastAgentTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GetBoardsService Service() => new(
        _h.Views,
        new BoardReading(
            _h.Views,
            new OpenPrBoardComposer(_h.Views, _facts, new NoSummaries(), _h.Slice.Profiles, _h.Slice.Clock, new BoardLiveSources(new FakeFleetStates(), new InMemorySessionSnapshot())),
            new CardStatuses(new FakeOpenPrIndex(), new InMemorySessionSnapshot(), _h.Slice.Clock),
            new FakeLaunchFiles()),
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

    private static WorkflowRunId Run(string number) => WorkflowRunId.From("stage-build@1:" + number);

    private Task Started(WorkflowRunId run) =>
        _h.Fold(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, _workflow, Revision: 1, """{"kind":"board_binding","payload":{"cardId":"crd-1"}}""", "owner", WorkflowRunMode.Live));

    private Task Finished(WorkflowRunId run, string status) =>
        _h.Fold(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, status, Error: null, "owner", WorkflowRunMode.Live));

    private Task Launched(WorkflowRunId run) =>
        _h.Fold(EventTypes.LaunchStarted, new LaunchStarted(
            A.FirstLaunchId, A.FirstItemId, LaunchMode.Open, AgentId.From("antigravity"), SessionId: null, "sindri ITM-1",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux", "attach"], CatalogSource.Builtin, "hash")
        { Run = run.Value, Node = "build" });

    [Theory]
    [InlineData("succeeded")]
    [InlineData("failed")]
    public async Task An_ended_run_that_started_an_agent_still_says_so(string status)
    {
        await Seed();
        await Started(Run("1"));
        await Launched(Run("1"));
        Assert.True((await Card()).HadAgent);

        await _h.Fold(EventTypes.SessionEnded, new SessionEnded(A.FirstLaunchId, SessionEndReason.Exit, 0));
        await Finished(Run("1"), status);

        var card = await Card();
        Assert.Equal((true, status, null, 0), (card.HadAgent, card.LatestRun?.Status, card.LatestRun?.LaunchSession, card.Sessions.Count));
        Assert.Contains("\"hadAgent\":true", Wire(card), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_older_runs_agent_counts_when_the_latest_run_started_none()
    {
        await Seed();
        await Started(Run("1"));
        await Launched(Run("1"));
        await _h.Fold(EventTypes.SessionEnded, new SessionEnded(A.FirstLaunchId, SessionEndReason.Exit, 0));
        await Finished(Run("1"), "failed");
        await Started(Run("2"));
        await Finished(Run("2"), "succeeded");

        var card = await Card();

        Assert.Equal(Run("2"), card.LatestRun?.RunId);
        Assert.True(card.HadAgent);
    }

    [Fact]
    public async Task A_run_that_started_no_agent_says_nothing()
    {
        await Seed();
        await Started(Run("1"));
        await Finished(Run("1"), "succeeded");
        await Launched(WorkflowRunId.From("another@1:1"));

        var card = await Card();

        Assert.Equal((false, true), (card.HadAgent, card.LatestRun is not null));
        Assert.DoesNotContain("hadAgent", Wire(card), StringComparison.Ordinal);
    }

    private static string Wire(BoardCardView card) => Encoding.UTF8.GetString(AwJson.Serialize(card, SliceHarness.Json));

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
