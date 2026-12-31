using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The board's read-side composition (D14): bound cards get their open PR's live state, open PRs no card is bound to become PR-only cards, CI comes from the cached summary or
/// reads as unknown, and the "PRs left behind" count leaves out hands-off cards and drafts. Nothing is stored, so it survives a views rebuild by construction.
/// </summary>
public sealed class OpenPrBoardComposerTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();
    private readonly Summaries _summaries = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Pr(int number) => BoardPulls.Repo + "#" + number.ToString(CultureInfo.InvariantCulture);

    private OpenPrBoardComposer Composer() => new(_h.Views, _facts, _summaries, _h.Slice.Profiles, _h.Slice.Clock, new BoardLiveSources(new FakeFleetStates(), new InMemorySessionSnapshot()));

    private async Task Board(BoardPrSyncSettings? sync = null, string? login = "thor")
    {
        var profile = new SindriProfile(1, "thor", Review: login is null ? null : new PrReviewSettings(Login: login), Boards: sync is null ? null : new BoardSettings(sync));
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "In Review", "Done"], Repo: null));
    }

    private void Open(params ReviewPull[] pulls) =>
        _facts.With(new ReviewFactsSnapshot(pulls, new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

    private async Task<ComposedBoard> Compose() => (await Composer().Compose(_board, Token)).Value!;

    [Fact, Trait("Lane", "unit")]
    public async Task An_unknown_board_reads_as_null() =>
        Assert.Null((await Composer().Compose(BoardId.From("nope"), Token)).Value);

    [Fact, Trait("Lane", "unit")]
    public async Task An_open_pr_no_card_is_bound_to_is_a_pr_only_card_and_a_draft_goes_to_drafts()
    {
        await Board();
        Open(BoardPulls.Open(7), BoardPulls.Open(8) with { Draft = true });

        var composed = await Compose();

        Assert.Empty(composed.Cards);
        List<(string, string)> expected = [(Pr(7), BoardPrOnlyCard.InReview), (Pr(8), BoardPrOnlyCard.Drafts)];
        Assert.Equal(expected, composed.PrOnly.Select(static c => (c.Pr.Pr, c.Column)).Order());
        Assert.True(composed.Github!.Usable);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_bound_card_takes_its_pr_live_state_and_the_pr_is_not_also_a_pr_only_card()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "In Review", "Radar", "ENG-1", "JThorare/Agentic-Workflow#7"));
        Open(BoardPulls.Open(7).Approved());
        _summaries.Put(7, ReviewCi.Pass);

        var composed = await Compose();

        var card = Assert.Single(composed.Cards);
        Assert.Equal((Pr(7), BoardReview.Approved, (ReviewCi?)ReviewCi.Pass, false, (BoardRadar?)BoardRadar.ReadyMerge), (card.Pr!.Pr, card.Pr.Review, card.Pr.Ci, card.Pr.Conflict, card.Pr.Radar));
        Assert.Empty(composed.PrOnly);
        Assert.Equal(1, composed.LeftBehind);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_approved_pr_whose_check_was_cancelled_names_the_check_and_is_not_ready_to_merge()
    {
        await Board();
        Open(BoardPulls.Open(7).Approved());
        _summaries.Put(7, ReviewCi.Cancelled, "Bash tests");

        var pr = Assert.Single((await Compose()).PrOnly).Pr;

        Assert.Equal(((ReviewCi?)ReviewCi.Cancelled, "Bash tests", null), (pr.Ci, pr.NotRun, pr.Radar));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_closed_or_blocked_pr_is_not_in_the_open_records_so_its_card_shows_no_pr_state()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "In Review", "Radar", IssueKey: null, Pr(7)));
        Open();   // OpenPulls keeps only removed_at IS NULL AND blocked = 0: a closed or blocked PR never reaches the board

        var composed = await Compose();

        Assert.Null(Assert.Single(composed.Cards).Pr);
        Assert.Equal(0, composed.LeftBehind);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_head_with_no_cached_summary_reads_as_ci_unknown()
    {
        await Board();
        _h.Slice.Clock.Advance(TimeSpan.FromHours(2));
        Open(BoardPulls.Open(7));

        var status = Assert.Single((await Compose()).PrOnly).Pr;

        Assert.Null(status.Ci);
        Assert.Null(status.Radar);   // no failing check is known, and two hours is not stale
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Mine_shows_the_owners_and_the_locally_bound_prs_and_all_shows_every_one()
    {
        await Board();
        await _h.Fold(EventTypes.WorktreeTracked, new WorktreeTracked(A.Worktree("wt-1"), BoardPulls.Repo, "/w/9", "feat/9", Session: null, Card: null, Pr(9)));
        Open(BoardPulls.Open(7), BoardPulls.Open(8, author: "stranger"), BoardPulls.Open(9, author: "bot"));

        var mine = await Compose();
        _h.Slice.Profiles.Live = _h.Slice.Profiles.Live.Value with { Profile = _h.Slice.Profiles.Live.Value.Profile with { Boards = new BoardSettings(new BoardPrSyncSettings(BoardPrFilter.All)) } };
        var all = await Compose();

        List<string> shown = [Pr(7), Pr(9)];
        Assert.Equal(shown, mine.PrOnly.Select(static c => c.Pr.Pr).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal([A.Worktree("wt-1").Value], mine.PrOnly.Single(static c => c.Pr.Pr.EndsWith("#9", StringComparison.Ordinal)).Worktrees, StringComparer.Ordinal);
        Assert.Equal(3, all.PrOnly.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Left_behind_counts_radar_prs_but_not_hands_off_cards_or_drafts()
    {
        await Board(new BoardPrSyncSettings(StaleHours: 1));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "In Review", "Radar", IssueKey: null, Pr(7)));
        await _h.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(_card, HandsOff: true, Version: 2));
        _h.Slice.Clock.Advance(TimeSpan.FromHours(3));
        Open(BoardPulls.Open(7), BoardPulls.Open(8), BoardPulls.Open(9) with { Draft = true });

        var composed = await Compose();

        Assert.Equal(BoardRadar.StaleIdle, composed.Cards.Single().Pr!.Radar);
        Assert.Equal(BoardRadar.StaleIdle, composed.PrOnly.Single(static c => !c.Pr.Draft).Pr.Radar);
        Assert.Equal(1, composed.LeftBehind);   // #8 only: #7 is hands-off, #9 a parked draft
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_done_card_whose_pr_is_still_open_counts_as_left_behind()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Done", "Radar", "ENG-1", Pr(7)));
        Open(BoardPulls.Open(7).Approved());
        _summaries.Put(7, ReviewCi.Pass);

        var composed = await Compose();

        Assert.Equal((BoardRadar.ReadyMerge, 1), (composed.Cards.Single().Pr!.Radar, composed.LeftBehind));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_facts_read_is_the_boards_error()
    {
        await Board();
        _ = _facts.Failing(Core.SindriErrors.AuthRefused.With("no caller"));

        Assert.Equal(Core.SindriErrors.AuthRefused.Code, (await Composer().Compose(_board, Token)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Archived_cards_are_hidden_from_the_active_board_and_reappear_when_reopened()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "In Review", "Merged fix", IssueKey: null, Pr(7)));
        await _h.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(_card, "Done", Version: 2) { Archived = true });

        var whileArchived = await Compose();
        Assert.Empty(whileArchived.Cards);

        await _h.Fold(EventTypes.BoardCardReopened, new BoardCardReopened(_card, "In Progress", "Reverted by acme/api#99", "acme/api#99", Version: 3));

        var afterReopen = await Compose();
        var shown = Assert.Single(afterReopen.Cards);
        Assert.Equal((_card, "In Progress", false), (shown.Card.Id, shown.Card.Column, shown.Card.Archived));
    }

    private sealed class Summaries : IReviewSummaries
    {
        private readonly Dictionary<int, ReviewSummary> _byNumber = [];

        public void Put(int number, ReviewCi ci, string? notRun = null) => _byNumber[number] = new ReviewSummary(BoardPulls.Sha, ci, RequiredOpen: null, KnownInstants.Epoch, NotRun: notRun);

        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(_byNumber.TryGetValue(pull.Number, out var s) && s.Sha == sha ? s : null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
