using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The 'board-pr-sweep' service (D14): a tracked worktree bound to a PR that left the open records turns reclaimable through one 'board.pr.closed'; a PR still open, a repo the
/// GitHub source doesn't read, or a source that can't be trusted yet closes nothing; a replayed pass writes nothing twice.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardPrSweepServiceTests
{
    private const string Pr = "jthorare/agentic-workflow#42";

    private readonly ViewsHarness _v = new();
    private readonly Index _index = new();
    private LeaseGrant? _grant;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private BoardPrSweepService Service() => new(_v.Views, _index, _v.Slice.Store, _v.Slice.Events);

    /// <summary>The worktree manager's id for a one-letter test name: 'wt_' and 12 hex digits.</summary>
    private static string Wt(string name) => "wt_00000000000" + name;

    private Task Track(string id, string? pr, string repo = BoardPulls.Repo) =>
        _v.Fold(EventTypes.WorktreeTracked, new WorktreeTracked(WorktreeId.From(Wt(id)), repo, "/w/" + id, "feat/" + id, Session: null, Card: null, pr));

    [Fact]
    public async Task A_bound_pr_that_left_the_open_records_makes_its_worktree_reclaimable_once()
    {
        await Track("a", Pr);
        await Track("b", "jthorare/agentic-workflow#43");
        await Track("c", pr: null);
        _index.Answer(open: ["jthorare/agentic-workflow#43"]);

        var first = await Tick();
        var second = await Tick();

        var closed = Assert.Single(await Closed());
        Assert.Equal((Pr, BoardPrCloseReason.Binding, null), (closed.Pr, closed.Reason, closed.Merged));
        Assert.Equal([Wt("a")], closed.Worktrees.Select(static w => w.Value), StringComparer.Ordinal);
        Assert.False(first.Idle);
        Assert.True(second.Idle);   // 'a' is reclaimable now, so the next pass has nothing to release
        Assert.True((await _v.Views.Get<WorktreeRow>(ViewNames.Worktrees, Wt("a"), Token)).Value!.Reclaimable);
        Assert.False((await _v.Views.Get<WorktreeRow>(ViewNames.Worktrees, Wt("b"), Token)).Value!.Reclaimable);
    }

    [Fact]
    public async Task A_repo_the_github_source_does_not_read_closes_nothing()
    {
        await Track("a", "someone/else#1", repo: "someone/else");
        _index.Answer(open: []);

        _ = await Tick();

        Assert.Empty(await Closed());
    }

    [Fact]
    public async Task A_source_that_is_down_or_not_fully_read_closes_nothing_and_no_bound_worktree_skips_the_read()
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

    [Fact]
    public async Task A_failed_read_is_the_passes_error()
    {
        await Track("a", Pr);
        _index.Fail(Core.SindriErrors.InvalidInput.With("boom"));

        var result = await Service().Run(new ScheduledRun(await Grant(), _v.Slice.Clock.GetUtcNow()), Token);

        Assert.True(result.IsError);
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
        private Result<OpenPrSnapshot?> _answer = Results.Success<OpenPrSnapshot?>(value: null);

        public int Reads { get; private set; }

        public void Answer(IReadOnlyList<string> open) =>
            _answer = new OpenPrSnapshot(open.ToHashSet(StringComparer.Ordinal), new HashSet<string>([BoardPulls.Repo], StringComparer.Ordinal));

        public void Untrusted() => _answer = Results.Success<OpenPrSnapshot?>(value: null);

        public void Fail(Error error) => _answer = error;

        public ValueTask<Result<OpenPrSnapshot?>> Read(CancellationToken cancellationToken)
        {
            Reads++;
            return ValueTask.FromResult(_answer);
        }
    }
}
