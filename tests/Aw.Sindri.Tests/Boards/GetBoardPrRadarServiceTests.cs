using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>board_pr_radar's read (Boards PR 8, D14): the PRs with a radar bucket, once each across boards, most idle first, with hands-off cards left out and nothing stored.</summary>
public sealed class GetBoardPrRadarServiceTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardId _other = BoardId.From("brd-2");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Pr(int number) => BoardPulls.Repo + "#" + number.ToString(CultureInfo.InvariantCulture);

    private GetBoardPrRadarService Service() => new(
        _h.Views, new OpenPrBoardComposer(_h.Views, _facts, new NoSummaries(), _h.Slice.Profiles, _h.Slice.Clock, new BoardLiveSources(new FakeFleetStates(), new InMemorySessionSnapshot())), _h.Progress,
        new FixedCallerContextAccessor(A.Caller().Session().Build()));

    private async Task Boards(int staleHours = 1)
    {
        var profile = new SindriProfile(1, "thor", Review: new PrReviewSettings(Login: "thor"), Boards: new BoardSettings(new BoardPrSyncSettings(StaleHours: staleHours)));
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "In Review", "Done"], Repo: null));
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_other, "Second", ["Todo", "Done"], Repo: null));
    }

    private void Open(params ReviewPull[] pulls) =>
        _facts.With(new ReviewFactsSnapshot(pulls, new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

    [Fact, Trait("Lane", "unit")]
    public async Task It_lists_each_left_behind_pr_once_across_boards_oldest_change_first()
    {
        await Boards();
        _h.Slice.Clock.Advance(TimeSpan.FromHours(5));
        Open(BoardPulls.Open(7, updatedAt: KnownInstants.Epoch + TimeSpan.FromHours(2)), BoardPulls.Open(8, updatedAt: KnownInstants.Epoch + TimeSpan.FromHours(1)));

        var radar = (await Service().Handle(new GetBoardPrRadarRequest(), Token)).Value;

        Assert.Equal([Pr(8), Pr(7)], radar.Prs.Select(static p => p.Pr), StringComparer.Ordinal);
        Assert.All(radar.Prs, static p => Assert.Equal(BoardRadar.StaleIdle, p.Radar));
        Assert.All(radar.Prs, static p => Assert.Equal("Work", p.Board));   // found on the first board; the second board shows the same PRs but lists them once
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hands_off_card_and_a_pr_with_no_bucket_are_left_out()
    {
        await Boards();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "In Review", "Radar", IssueKey: null, Pr(7)));
        await _h.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(_card, HandsOff: true, Version: 2));
        Open(BoardPulls.Open(7), BoardPulls.Open(8));   // no time has passed: nothing is stale yet

        var radar = (await Service().Handle(new GetBoardPrRadarRequest(), Token)).Value;

        Assert.Empty(radar.Prs);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_board_is_read_by_id_and_an_unknown_one_is_not_found()
    {
        await Boards();
        _h.Slice.Clock.Advance(TimeSpan.FromHours(3));
        Open(BoardPulls.Open(7));

        var one = (await Service().Handle(new GetBoardPrRadarRequest(_other.Value), Token)).Value;
        var missing = await Service().Handle(new GetBoardPrRadarRequest("brd-nope"), Token);

        Assert.Equal("Second", Assert.Single(one.Prs).Board);
        Assert.Equal(Core.SindriErrors.BoardNotFound.Code, missing.Error.Code);
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>> ReadMany(IReadOnlyDictionary<ReviewPullRef, string> heads, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<IReadOnlyDictionary<ReviewPullRef, ReviewSummary>>(new Dictionary<ReviewPullRef, ReviewSummary>()));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
