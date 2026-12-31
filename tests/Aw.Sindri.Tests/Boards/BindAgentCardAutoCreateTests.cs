using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.BindAgent;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Auto-creating or reusing a real tracked issue board card when an agent binds itself via agent_bind --issue.</summary>
public sealed class BindAgentCardAutoCreateTests
{
    private const string Launch = "LCH-00000000000000000000000000000009";
    private static readonly BoardId _board = BoardId.From("brd-roadmap");
    private static readonly SessionId _session = SessionId.From("sess-auto");

    private readonly ViewsHarness _h = new();
    private readonly FakeIssueLookup _lookup = new();
    private readonly InMemorySessionSnapshot _snapshot = new();
    private readonly RecordingCards _cards = new();
    private readonly FakeCardAutomationGate _gate = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BindAgentService Service() => new(
        _h.Slice.Callers,
        new BindAgentPeers(
            new FixedLaunch(_session),
            new RexBlockSessions(new FakeFleetStates(), new FakeProcessTable()),
            new BindAgentCardResolver(_h.Views, _cards, _gate, _snapshot, _lookup)),
        _h.Views,
        _h.Slice.Held,
        _h.Slice.Store,
        _h.Slice.Events);

    [Fact, Trait("Lane", "unit")]
    public async Task Binding_a_Linear_issue_with_no_card_auto_creates_a_card_in_In_Progress_with_the_tracker_title()
    {
        _ = await _h.Slice.HoldLease();
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Roadmap", ["Backlog", "To Do", "In Progress", "Done"], "vitalizecare/web-app"));
        var linearSource = BoardCardIds.Linear("linear:issue/11111111-2222-3333-4444-555555555555")!;   // why: valid UUID literal
        _lookup.Matches["FRN-8949"] = new IssueTitleMatch("Solver fleet retirement", linearSource);
        using var entered = _h.Slice.Callers.Enter(A.Caller().Launched(Launch).InRepo("web-app").Build());

        var result = await Service().Handle(new BindAgentRequest(Issue: "FRN-8949"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        var upserted = Assert.Single(_cards.Upserts);
        Assert.Equal((_board, "Solver fleet retirement", "FRN-8949", "In Progress", BoardCardSource.Linear),
            (upserted.Board, upserted.Title, upserted.IssueKey, upserted.Column, upserted.Source.Kind));
        Assert.Equal(BoardCardIds.For(_board, upserted.Source).Value, result.Value.Card);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Binding_a_GitHub_issue_uses_explicit_title_or_clean_issue_fallback_and_reuses_existing_card()
    {
        _ = await _h.Slice.HoldLease();
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Roadmap", ["To Do", "In Progress", "Done"], "jthorare/agentic-workflow"));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Launched(Launch).InRepo("agentic-workflow").Build());

        var created = await Service().Handle(new BindAgentRequest(Issue: "GH-5430", Title: "Fix Healthy descender clip"), Token);
        Assert.True(created.IsSuccess);
        var first = Assert.Single(_cards.Upserts);
        Assert.Equal(("Fix Healthy descender clip", "GH-5430", "In Progress"), (first.Title, first.IssueKey, first.Column));

        var fallback = await Service().Handle(new BindAgentRequest(Issue: "GH-5512"), Token);
        Assert.True(fallback.IsSuccess);
        Assert.Equal("Issue #5512", _cards.Upserts[1].Title);

        var existingId = BoardCardId.From("crd-existing");
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(existingId, _board, "To Do", "Already tracked", "GH-9001", PrimaryPr: null));
        var reused = await Service().Handle(new BindAgentRequest(Issue: "GH-9001"), Token);
        Assert.True(reused.IsSuccess);
        Assert.Equal(existingId.Value, reused.Value.Card);
        Assert.Equal(2, _cards.Upserts.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_bind_adds_no_card_while_the_issue_keys_lock_is_held()
    {
        _ = await _h.Slice.HoldLease();
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Roadmap", ["To Do", "In Progress", "Done"], "acme/app"));
        using var entered = _h.Slice.Callers.Enter(A.Caller().Launched(Launch).InRepo("app").Build());
        var release = new TaskCompletionSource();
        var holder = _gate.Owner(
            BoardCardIds.For(_board, BoardCardIds.OfIssueKey("ENG-1")),
            async _ =>
            {
                await release.Task;
                return Results.Success(value: true);
            },
            Token).AsTask();

        var binding = Service().Handle(new BindAgentRequest(Issue: "ENG-1"), Token).AsTask();
        var first = await Task.WhenAny(binding, Task.Delay(TimeSpan.FromMilliseconds(200), TimeProvider.System, Token));
        Assert.NotSame(binding, first);
        Assert.Empty(_cards.Upserts);
        release.SetResult();
        _ = await holder;

        Assert.True((await binding).IsSuccess);
        _ = Assert.Single(_cards.Upserts);
    }

    private sealed class FixedLaunch(SessionId session) : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<LaunchRow?>(new LaunchRow(
                launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From("antigravity"), "engine", LaunchState.Started,
                KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: session, ReportedSessionId: null,
                TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null,
                new LaunchStep(), Sequence: 1)));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeIssueLookup : IIssueTitleLookup
    {
        public Dictionary<string, IssueTitleMatch> Matches { get; } = new(StringComparer.OrdinalIgnoreCase);

        public ValueTask<IssueTitleMatch?> Find(string issueKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Matches.TryGetValue(issueKey, out var found) ? found : null);
    }

    private sealed class RecordingCards : IBoardCards
    {
        public List<BoardCardUpsert> Upserts { get; } = [];

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken)
        {
            Upserts.Add(upsert);
            var id = BoardCardIds.For(upsert.Board, upsert.Source);
            var row = new BoardCardRow(id, upsert.Board, upsert.Column ?? "In Progress", upsert.Title, upsert.IssueKey, upsert.PrimaryPr, HandsOff: false, Version: 1, KnownInstants.Epoch, upsert.Source);
            return ValueTask.FromResult(Results.Success(new BoardCardWritten(row, Changed: true, Sequence: Upserts.Count)));
        }

        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
