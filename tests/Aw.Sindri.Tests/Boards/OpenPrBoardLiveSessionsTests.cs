using System.Text.Json;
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
/// Read-side composition of live agent sessions on boards: matches live sessions to a board by repo, resolves Rex blocks from <see cref="HostInfo.RexBlock"/> first
/// (falling back to aw:fleet REX_BLOCK), attaches unlinked sessions to stored cards by issue key, and synthesizes read-side <see cref="BoardSessionOnlyCard"/> cards for
/// remaining unbound live sessions without writing to the ledger.
/// </summary>
public sealed class OpenPrBoardLiveSessionsTests
{
    private const string RealRexBlock = "block:01a285c6-dc87-7b00-937d-435834b3d14d";
    private const string SecondRexBlock = "block:01a285c6-dc87-7b00-937d-435834b3d14e";

    private static readonly BoardId _board = BoardId.From("brd-web");
    private static readonly BoardId _otherBoard = BoardId.From("brd-other");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly BoardCardId _otherCard = BoardCardId.From("crd-other");

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();
    private readonly FakeFleetStates _fleet = new();
    private readonly InMemorySessionSnapshot _snapshot = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task SetupBoard(string? repo = "vitalizecare/web-app", IReadOnlyList<string>? columns = null)
    {
        var profile = new SindriProfile(
            1,
            "joi",
            Repos: [new RepoEntry("web-app", "/Users/joi/work/web-app"), new RepoEntry("agentic-workflow", "/Users/joi/personal/agentic-workflow")],
            Review: new PrReviewSettings(Login: "joi"));
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "web-app", columns ?? ["To Do", "In Progress", "In Review", "Done"], repo));
        _ = _facts.With(new ReviewFactsSnapshot([], new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));
    }

    private async Task<ComposedBoard> Compose(BoardId? board = null) =>
        (await new OpenPrBoardComposer(_h.Views, _facts, new NoSummaries(), _h.Slice.Profiles, _h.Slice.Clock, _fleet, _snapshot).Compose(board ?? _board, Token)).Value!;

    private void Publish(params ObservedSession[] sessions) =>
        _snapshot.Publish(new SessionSnapshot(sessions, [], [], KnownInstants.Epoch));

    private static ObservedSession Session(
        string id,
        string provider = "claude-code",
        string? repo = "web-app",
        string? title = null,
        SessionState state = SessionState.Running,
        string? rexBlock = null,
        string? cwd = null,
        bool tmux = false,
        string? lane = null)
    {
        var host = tmux
            ? new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("/tmp/tmux-1/default", "default", "work", "%1"), RexBlock = rexBlock }
            : rexBlock is not null
                ? new HostInfo("rex", "Rex") { RexBlock = rexBlock }
                : HostInfo.Unknown;
        return new ObservedSession(new SessionRef(AgentId.From(provider), SessionId.From(id)), 100, 1, state, StateSource.Record, KnownInstants.Epoch)
        {
            Repo = repo is not null ? RepoName.From(repo) : null,
            Title = title,
            Cwd = cwd,
            Host = host,
            Lane = lane,
        };
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Unbound_live_rex_sessions_matching_board_repo_appear_as_SessionOnly_cards_in_In_Progress()
    {
        await SetupBoard("vitalizecare/web-app");
        Publish(
            Session("ses-1", "claude-code", "web-app", "FRN-8943 census input capped at 100", SessionState.Running, RealRexBlock, "/Users/joi/repos/aw-wt/web-app/frn-8943-cap"),
            Session("ses-other", "codex", "agentic-workflow", "Unrelated repo work", SessionState.Running, SecondRexBlock));

        var composed = await Compose();

        var card = Assert.Single(composed.SessionOnly!);
        Assert.Equal("sess:claude-code/ses-1", card.Key);
        Assert.Equal("In Progress", card.Column);
        Assert.Equal("FRN-8943", card.IssueKey);
        Assert.Equal("census input capped at 100", card.Title);
        Assert.Equal("claude-code", card.Provider);
        Assert.Equal(SessionState.Running, card.State);
        Assert.Equal(["claude-code/ses-1"], card.Sessions);
        Assert.Equal([RealRexBlock], card.RexBlocks);
        Assert.False(card.TmuxBacked);
        Assert.Equal("frn-8943-cap", card.Worktree);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Falls_back_to_first_column_when_board_has_no_In_Progress_column()
    {
        await SetupBoard("vitalizecare/web-app", ["Backlog", "In Review", "Done"]);
        Publish(Session("ses-1", title: "Investigate timeout", rexBlock: RealRexBlock));

        var composed = await Compose();

        var card = Assert.Single(composed.SessionOnly!);
        Assert.Equal("Backlog", card.Column);
        Assert.Equal("Investigate timeout", card.Title);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Host_RexBlock_is_preferred_over_fleet_and_fleet_is_fallback()
    {
        await SetupBoard("vitalizecare/web-app");
        _ = _fleet
            .With(new FleetStateFile(AgentId.From("claude-code"), SessionId.From("ses-host"), HookState.Running, KnownInstants.Epoch) { Env = new Dictionary<string, string>(StringComparer.Ordinal) { ["REX_BLOCK"] = "blk-old-fleet" } })
            .With(new FleetStateFile(AgentId.From("codex"), SessionId.From("ses-fleet"), HookState.Running, KnownInstants.Epoch) { Env = new Dictionary<string, string>(StringComparer.Ordinal) { ["REX_BLOCK"] = SecondRexBlock } });
        Publish(
            Session("ses-host", "claude-code", "web-app", "Host wins", SessionState.Running, rexBlock: RealRexBlock),
            Session("ses-fleet", "codex", "web-app", "Fleet fallback", SessionState.Running, rexBlock: null));

        var composed = await Compose();

        var byId = composed.SessionOnly!.ToDictionary(static c => c.Key, StringComparer.Ordinal);
        Assert.Equal([RealRexBlock], byId["sess:claude-code/ses-host"].RexBlocks);
        Assert.Equal([SecondRexBlock], byId["sess:codex/ses-fleet"].RexBlocks);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Live_session_matching_stored_card_IssueKey_attaches_without_duplicate()
    {
        await SetupBoard("vitalizecare/web-app");
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "In Progress", "Census input capped at 100", "FRN-8943", PrimaryPr: null));
        Publish(Session("ses-9", "claude-code", "web-app", "FRN-8943 census input capped at 100", SessionState.Running, RealRexBlock));

        var composed = await Compose();

        var card = Assert.Single(composed.Cards);
        Assert.Equal(["claude-code/ses-9"], card.Sessions);
        Assert.Equal([RealRexBlock], card.RexBlocks);
        Assert.Null(composed.SessionOnly);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Live_session_with_lowercase_worktree_matches_stored_card_IssueKey()
    {
        await SetupBoard("vitalizecare/web-app");
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "In Progress", "Census input capped at 100", "FRN-8943", PrimaryPr: null));
        Publish(Session("ses-10", "antigravity", "web-app", title: null, SessionState.Asking, RealRexBlock, cwd: "/Users/joi/repos/aw-wt/web-app/frn-8943-census-cap"));

        var composed = await Compose();

        var card = Assert.Single(composed.Cards);
        Assert.Equal(["antigravity/ses-10"], card.Sessions);
        Assert.Equal([RealRexBlock], card.RexBlocks);
        Assert.Null(composed.SessionOnly);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Live_session_already_linked_via_SessionLinks_gets_Host_RexBlock_without_duplicate()
    {
        await SetupBoard("vitalizecare/web-app");
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "In Progress", "Explicitly bound card", IssueKey: null, PrimaryPr: null));
        await _h.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From("ses-linked"), ProjectId: null, IssueKey: null, PrimaryPr: null, _card));
        Publish(Session("ses-linked", "claude-code", "web-app", "Working on card", SessionState.Running, RealRexBlock));

        var composed = await Compose();

        var card = Assert.Single(composed.Cards);
        Assert.Equal(["ses-linked"], card.Sessions);
        Assert.Equal([RealRexBlock], card.RexBlocks);
        Assert.Null(composed.SessionOnly);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Live_session_linked_to_another_board_is_not_synthesized_here()
    {
        await SetupBoard(repo: null);
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_otherBoard, "Other", ["To Do", "In Progress"], Repo: null));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_otherCard, _otherBoard, "In Progress", "Other board card", IssueKey: null, PrimaryPr: null));
        await _h.Fold(EventTypes.SessionLinked, new SessionLinked(SessionId.From("ses-other-board"), ProjectId: null, IssueKey: null, PrimaryPr: null, _otherCard));
        Publish(Session("ses-other-board", "claude-code", "web-app", "Bound elsewhere", SessionState.Running, RealRexBlock));

        var composed = await Compose(_board);

        Assert.Null(composed.SessionOnly);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task SessionOnly_orders_asking_then_running_then_idle_and_marks_TmuxBacked()
    {
        await SetupBoard("vitalizecare/web-app");
        Publish(
            Session("ses-idle", "cursor", "web-app", "Idle session", SessionState.Idle, RealRexBlock),
            Session("ses-run", "codex", "web-app", "Running tmux", SessionState.Running, SecondRexBlock, tmux: true),
            Session("ses-ask", "claude-code", "web-app", "Asking approval", SessionState.Asking, RealRexBlock));

        var composed = await Compose();

        Assert.Equal(
            [("sess:claude-code/ses-ask", SessionState.Asking, false), ("sess:codex/ses-run", SessionState.Running, true), ("sess:cursor/ses-idle", SessionState.Idle, false)],
            composed.SessionOnly!.Select(static c => (c.Key, c.State, c.TmuxBacked)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task SessionOnly_is_omitted_from_JSON_when_no_unbound_sessions_exist()
    {
        await SetupBoard("vitalizecare/web-app");

        var composed = await Compose();
        var json = AwJson.Serialize(composed, SliceHarness.Json);
        using var doc = JsonDocument.Parse(json);

        Assert.Null(composed.SessionOnly);
        Assert.False(doc.RootElement.TryGetProperty("sessionOnly", out _));
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
