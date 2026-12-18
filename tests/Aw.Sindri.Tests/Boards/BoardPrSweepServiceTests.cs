using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The 'board-pr-sweep' service (D14) over a set answer of the index: a tracked worktree bound to a PR the index says closed turns reclaimable through one 'board.pr.closed'; a PR
/// the index doesn't name, or an index that can't answer, closes nothing; a replayed pass writes nothing twice. What the index itself answers over Context's stored records (no
/// record, a failing source) is <see cref="ContextOpenPrIndexTests"/>.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardPrSweepServiceTests
{
    private const string Pr = "jthorare/agentic-workflow#42";

    private readonly ViewsHarness _v = new();
    private readonly Index _index = new();
    private readonly FakeCardRuns _runs = new();
    private LeaseGrant? _grant;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BoardPrSweepService Service(BoardRevertWatch? reverts = null) =>
        new(_v.Views, _index, _v.Slice.Store, _v.Slice.Events, reverts ?? BoardSweepParts.NoReverts(_index, _v.Views), _v.Watch(),
            new BoardHandsOffSweep(_v.Views, new FakeCardAutomationGate(), new BoardCardRunStop(_runs), _v.Slice.Store, _v.Progress));

    private Task Track(string id, string? pr, string repo = BoardPulls.Repo) =>
        _v.Fold(EventTypes.WorktreeTracked, new WorktreeTracked(A.Worktree(id), repo, "/w/" + id, "feat/" + id, Session: null, Card: null, pr));

    [Fact]
    public async Task A_bound_pr_the_index_says_merged_makes_its_worktree_reclaimable_once()
    {
        await Track("a", Pr);
        await Track("b", "jthorare/agentic-workflow#43");
        await Track("c", pr: null);
        _index.Answer((Pr, Merged: true));

        var first = await Tick();
        var askedFirst = _index.Asked.Order(StringComparer.Ordinal).ToList();   // why: the fake keeps only the last read's keys
        var second = await Tick();

        var closed = Assert.Single(await Closed());
        Assert.Equal((Pr, BoardPrCloseReason.Binding, true), (closed.Pr, closed.Reason, closed.Merged));
        Assert.Equal([Pr, "jthorare/agentic-workflow#43"], askedFirst, StringComparer.Ordinal);   // only the bound PRs are asked about
        Assert.Equal(["jthorare/agentic-workflow#43"], _index.Asked, StringComparer.Ordinal);   // a reclaimable worktree is not asked about again
        Assert.Equal([A.Worktree("a").Value], closed.Worktrees.Select(static w => w.Value), StringComparer.Ordinal);
        Assert.False(first.Idle);
        Assert.True(second.Idle);   // 'a' is reclaimable now, so the next pass has nothing to release
        Assert.True((await _v.Views.Get<WorktreeRow>(ViewNames.Worktrees, A.Worktree("a").Value, Token)).Value!.Reclaimable);
        Assert.False((await _v.Views.Get<WorktreeRow>(ViewNames.Worktrees, A.Worktree("b").Value, Token)).Value!.Reclaimable);
    }

    [Fact]
    public async Task A_bound_pr_the_index_does_not_name_closes_nothing()
    {
        await Track("a", "someone/else#1", repo: "someone/else");
        await Track("b", Pr);
        _index.Answer();

        _ = await Tick();

        Assert.Empty(await Closed());
    }

    [Fact]
    public async Task An_index_that_cannot_answer_closes_nothing_and_no_bound_worktree_skips_the_read()
    {
        await Track("c", pr: null);
        _ = await Tick();
        Assert.Equal(0, _index.Reads);   // nothing bound: Context isn't read at all

        await Track("a", Pr);
        _index.Untrusted();
        var quiet = await Tick();

        Assert.True(quiet.Idle);
        Assert.Empty(await Closed());
    }

    /// <summary>The tick finishes what hands-off on could not (boards spec REQ-9): the runs still in flight on a hands-off card are cancelled, another card's are not.</summary>
    [Fact]
    public async Task A_tick_cancels_the_runs_left_on_hands_off_cards_and_says_so()
    {
        var off = BoardCardId.From("crd_off");
        var on = BoardCardId.From("crd_on");
        await _v.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(off, BoardId.From("brd_1"), "To Do", "Off", IssueKey: null, PrimaryPr: null));
        await _v.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(on, BoardId.From("brd_1"), "To Do", "On", IssueKey: null, PrimaryPr: null));
        await _v.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(off, HandsOff: true, Version: 2));
        _runs.Add(RunOf(off, 1));
        _runs.Add(RunOf(on, 2));

        var first = await Tick();
        var second = await Tick();

        Assert.Equal((CardGateRig.Run(1), "service:board-pr-sweep"), Assert.Single(_runs.Cancelled));
        Assert.Equal((false, true), (first.Idle, second.Idle));
        Assert.Contains("1 run(s) of hands-off cards cancelled", first.Summary, StringComparison.Ordinal);
    }

    private static WorkflowRun RunOf(BoardCardId card, int occurrence) =>
        new(CardGateRig.Run(occurrence), CardGateRig.Workflow, 1, CardGateRig.Trigger(card), WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null);

    [Fact]
    public async Task A_failed_read_is_the_passes_error()
    {
        await Track("a", Pr);
        _index.Fail(Core.SindriErrors.InvalidInput.With("boom"));

        var result = await Service().Run(new ScheduledRun(await Grant(), _v.Slice.Clock.GetUtcNow()), Token);

        Assert.True(result.IsError);
    }

    [Fact]
    public async Task A_failed_revert_watch_is_the_passes_error_and_the_worktrees_are_still_released()
    {
        await Track("a", Pr);
        _index.Answer((Pr, Merged: true));

        var result = await Service(BoardSweepParts.FailingReverts(Core.SindriErrors.InvalidInput.With("boom"), _index, _v.Views)).Run(new ScheduledRun(await Grant(), _v.Slice.Clock.GetUtcNow()), Token);

        Assert.Equal([Pr], (await Closed()).Select(static c => c.Pr), StringComparer.Ordinal);
        Assert.True(result.IsError);
        Assert.Equal(Core.SindriErrors.InvalidInput.Code, result.Error.Code);
    }

    [Fact]
    public async Task A_failed_revert_watch_is_the_passes_error_and_hands_off_runs_are_still_cancelled()
    {
        var off = BoardCardId.From("crd_off");
        await _v.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(off, BoardId.From("brd_1"), "To Do", "Off", IssueKey: null, PrimaryPr: null));
        await _v.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(off, HandsOff: true, Version: 2));
        _runs.Add(RunOf(off, 1));

        var result = await Service(BoardSweepParts.FailingReverts(Core.SindriErrors.InvalidInput.With("boom"), _index, _v.Views)).Run(new ScheduledRun(await Grant(), _v.Slice.Clock.GetUtcNow()), Token);

        Assert.Equal((CardGateRig.Run(1), "service:board-pr-sweep"), Assert.Single(_runs.Cancelled));
        Assert.True(result.IsError);
        Assert.Equal(Core.SindriErrors.InvalidInput.Code, result.Error.Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_box_with_no_profile_or_an_invalid_one_is_a_quiet_pass(bool invalid)
    {
        var error = invalid ? Core.SindriErrors.ProfileInvalid.With("bad") : Core.SindriErrors.ProfileMissing.With("none");

        var result = await Service(BoardSweepParts.FailingReverts(error, _index, _v.Views)).Run(new ScheduledRun(await Grant(), _v.Slice.Clock.GetUtcNow()), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        Assert.True(result.Value.Idle);
    }

    private async Task<LeaseGrant> Grant() => _grant ??= await _v.Slice.HoldLease();

    // One pass five minutes after the last, then the projector's fold of what it wrote.
    private async Task<ScheduledResult> Tick()
    {
        var grant = await Grant();
        _v.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        var before = (await Closed()).Count;
        var result = await Service().Run(new ScheduledRun(grant, _v.Slice.Clock.GetUtcNow()), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        foreach (var closed in (await Closed()).Skip(before))
        {
            await _v.Fold(EventTypes.BoardPrClosed, closed);
        }

        return result.Value;
    }

    private async Task<IReadOnlyList<BoardPrClosed>> Closed() =>
        [.. (await _v.Slice.Store.ReadAfter(0, 1000, Token)).Value.Where(static e => e.Envelope.Type == EventTypes.BoardPrClosed).Select(e => _v.Slice.Events.Payload<BoardPrClosed>(e).Value)];

    private sealed class Index : IOpenPrIndex
    {
        private Result<IReadOnlyDictionary<string, ClosedPull>?> _answer = Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(value: null);

        public int Reads { get; private set; }

        public IReadOnlyList<string> Asked { get; private set; } = [];

        public void Answer(params (string Pr, bool Merged)[] closed) =>
            _answer = Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(closed.ToDictionary(static c => c.Pr, static c => new ClosedPull(c.Merged), StringComparer.Ordinal));

        public void Untrusted() => _answer = Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(value: null);

        public void Fail(Error error) => _answer = error;

        public ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken)
        {
            Reads++;
            Asked = prs;
            return ValueTask.FromResult(_answer);
        }
    }
}
