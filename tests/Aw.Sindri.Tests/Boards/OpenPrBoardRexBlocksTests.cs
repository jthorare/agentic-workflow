using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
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

/// <summary>
/// "Open in Rex" on a board card (#5045): each card, stored or PR-only, serves the Rex blocks its live linked sessions run in, read from their aw:fleet state files' REX_BLOCK.
/// A session with no fleet state, whose session ended, or that the session collector doesn't see running (killed, rebooted, or no pass yet) serves none.
/// </summary>
public sealed class OpenPrBoardRexBlocksTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();
    private readonly FakeFleetStates _fleet = new();
    private readonly InMemorySessionSnapshot _snapshot = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Pr(int number) => BoardPulls.Repo + "#" + number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static FleetStateFile State(string session, string rexBlock, HookState state = HookState.Idle) =>
        new(AgentId.From("claude-code"), SessionId.From(session), state, DateTimeOffset.UnixEpoch) { Env = new Dictionary<string, string>(StringComparer.Ordinal) { ["REX_BLOCK"] = rexBlock } };

    private async Task<ComposedBoard> Compose() =>
        (await new OpenPrBoardComposer(_h.Views, _facts, new NoSummaries(), _h.Slice.Profiles, _h.Slice.Clock, new BoardLiveSources(_fleet, _snapshot)).Compose(_board, Token)).Value!;

    // the collector's pass: these sessions run, as claude-code like State()
    private void Running(params string[] sessions) => _snapshot.Publish(new SessionSnapshot(
        [.. sessions.Select(static s => new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(s)), 1, 1, SessionState.Idle, StateSource.Record, DateTimeOffset.UnixEpoch))],
        [], [], DateTimeOffset.UnixEpoch));

    private async Task Board(params ReviewPull[] pulls)
    {
        var profile = new SindriProfile(1, "thor", Review: new PrReviewSettings(Login: "thor"));
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "In Review", "Done"], Repo: null));
        _ = _facts.With(new ReviewFactsSnapshot(pulls, new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
    }

    private Task Link(string session, string? pr, BoardCardId? card) =>
        _h.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From(session), ProjectId: null, IssueKey: null, pr, card));

    [Fact, Trait("Lane", "unit")]
    public async Task A_stored_card_serves_the_rex_block_of_its_live_session()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Radar", IssueKey: null, PrimaryPr: null));
        await Link("ses_3", pr: null, _card);
        _ = _fleet.With(State("ses_3", "blk_3"));
        Running("ses_3");

        var card = Assert.Single((await Compose()).Cards);

        Assert.Equal(["ses_3"], card.Sessions);
        Assert.Equal(["blk_3"], card.RexBlocks);
    }

    // why: Open in Rex, Peek and the rail take the first one; links come by id, ended ones too
    [Fact, Trait("Lane", "unit")]
    public async Task A_card_lists_a_running_session_before_an_ended_one()
    {
        await Board(BoardPulls.Open(7));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Radar", IssueKey: null, PrimaryPr: null));
        await Link("ses_1", pr: null, _card);
        await Link("ses_2", pr: null, _card);
        await Link("ses_3", Pr(7), card: null);
        await Link("ses_4", Pr(7), card: null);
        Running("ses_2", "ses_4");

        var board = await Compose();

        Assert.Equal(["ses_2", "ses_1"], Assert.Single(board.Cards).Sessions);
        Assert.Equal(["ses_4", "ses_3"], Assert.Single(board.PrOnly).Sessions);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pr_only_card_serves_the_rex_block_of_its_live_session_and_not_of_an_ended_one()
    {
        await Board(BoardPulls.Open(7));
        await Link("ses_1", Pr(7), card: null);
        await Link("ses_2", Pr(7), card: null);
        _ = _fleet.With(State("ses_1", "blk_1")).With(State("ses_2", "blk_2", HookState.Ended));
        Running("ses_1", "ses_2");

        var card = Assert.Single((await Compose()).PrOnly);

        Assert.Equal("ses_1,ses_2", string.Join(',', card.Sessions.Order(StringComparer.Ordinal)));
        Assert.Equal(["blk_1"], card.RexBlocks);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_with_no_fleet_state_serves_no_rex_block()
    {
        await Board(BoardPulls.Open(7));
        await Link("ses_1", Pr(7), card: null);
        Running("ses_1");

        var card = Assert.Single((await Compose()).PrOnly);

        Assert.Equal(["ses_1"], card.Sessions);
        Assert.Empty(card.RexBlocks);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_idle_fleet_file_with_no_live_session_serves_no_block()
    {
        await Board(BoardPulls.Open(7));
        await Link("ses_1", Pr(7), card: null);
        _ = _fleet.With(State("ses_1", "blk_1"));
        Running("ses_other");

        var card = Assert.Single((await Compose()).PrOnly);

        Assert.Equal(["ses_1"], card.Sessions);
        Assert.Empty(card.RexBlocks);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_block_is_served_before_the_first_collector_pass()
    {
        await Board(BoardPulls.Open(7));
        await Link("ses_1", Pr(7), card: null);
        _ = _fleet.With(State("ses_1", "blk_1"));

        var card = Assert.Single((await Compose()).PrOnly);

        Assert.Equal(["ses_1"], card.Sessions);
        Assert.Empty(card.RexBlocks);
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
