using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>'sindri board list|show' (boards spec D14): the list from the boards view, one board composed with the open PRs, SND-BOARD-404 for an id nobody has, and a read with no caller refused.</summary>
public sealed class GetBoardsServiceTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();
    private readonly InMemorySessionSnapshot _snapshot = new();
    private readonly StubFleetStates _fleet = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GetBoardsService Service(bool caller = true) => new(
        _h.Views, new OpenPrBoardComposer(_h.Views, _facts, new NoSummaries(), _h.Slice.Profiles, _h.Slice.Clock, _fleet, _snapshot),
        new DefaultBoards(new BoardRepos(_h.Slice.Profiles, new FakeRepoScanTree(), _h.Slice.Clock, new DefaultBoardsSeen()), new BoardWriter(_h.Slice.Store, _h.Slice.Held, _h.Slice.Events), _h.Progress, new DefaultBoardsSeen()), _h.Progress,
        new FixedCallerContextAccessor(caller ? A.Caller().Human().Build() : null));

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
        _fleet.Files =
        [
            FleetFile("sess-live", "blk-live", HookState.Running),
            FleetFile("sess-ended", "blk-ended", HookState.Ended),
            FleetFile("sess-dead", "blk-dead", HookState.Running),
        ];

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
        _fleet.ReadError = SindriErrors.ServiceFailed.With("fleet dir unreadable");
        var onError = await Service().Handle(new GetBoardsRequest("brd-1"), Token);
        Assert.True(onError.IsSuccess);
        Assert.Empty(Assert.Single(onError.Value.Board!.Cards).RexBlocks);
    }

    private static FleetStateFile FleetFile(string session, string block, HookState state) =>
        new(AgentId.From("claude-code"), SessionId.From(session), state, KnownInstants.Epoch)
        {
            Env = new Dictionary<string, string>(StringComparer.Ordinal) { ["REX_BLOCK"] = block },
        };

    private sealed class StubFleetStates : IFleetStates
    {
        public IReadOnlyList<FleetStateFile> Files { get; set; } = [];

        public Error? ReadError { get; set; }

        public int ReadCalls { get; private set; }

        public Result<IReadOnlyList<FleetStateFile>> Read(CancellationToken cancellationToken)
        {
            ReadCalls++;
            return ReadError is { } error ? error : Results.Success(Files);
        }

        public int Prune(IReadOnlyCollection<SessionRef> live, DateTimeOffset now) => 0;
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
