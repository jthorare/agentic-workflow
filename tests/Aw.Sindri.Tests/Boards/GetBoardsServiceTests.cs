using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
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

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GetBoardsService Service(bool caller = true, Aw.Sindri.Core.Commands.CallerContext? who = null) => new(
        _h.Views, new OpenPrBoardComposer(_h.Views, _facts, new NoSummaries(), _h.Slice.Profiles, _h.Slice.Clock),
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

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_reading_a_board_sees_only_its_own_repos_decisions_and_no_repoless_ones()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-1"), _board, "Todo", "Ship it", IssueKey: null, PrimaryPr: null));
        var card = HomeRowId.From("card:crd-1");
        var ownId = HomeRowId.From("need:meta:default/own");
        var otherId = HomeRowId.From("need:meta:default/other");
        var dmId = HomeRowId.From("need:dm:slack/1");
        await _h.Fold(EventTypes.HomeRowRaised, new HomeRowRaised(HomeRowSamples.Row(ownId.Value, repo: "demo") with { Decision = new HomeDecision("meta:default/own", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: card) }, []));
        await _h.Fold(EventTypes.HomeRowRaised, new HomeRowRaised(HomeRowSamples.Row(otherId.Value, repo: "other") with { Decision = new HomeDecision("meta:default/other", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: card) }, []));
        await _h.Fold(EventTypes.HomeRowRaised, new HomeRowRaised(HomeRowSamples.Row(dmId.Value, kind: HomeKind.Dm) with { Repo = null, Decision = new HomeDecision("dm:slack/1", "d", HomeDecisionFacts.None, [], [], HomeUrgency.Blocking, "Answer", Card: card) }, []));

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

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
