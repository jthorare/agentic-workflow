using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Jobs;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Jobs;

[Lane(TestLane.Unit)]
public sealed class RebuildGateTests
{
    [Fact]
    public async Task Index_blocks_map_work_but_unrelated_jobs_can_run()
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new RebuildGate(new FakeTimeProvider(), () => false);
        var lines = new List<string>();
        var index = await gate.Enter(JobKind.From("BuildCodeIndex"), Job(1), automatic: true, lines.Add, ct);
        var map = gate.Enter(JobKind.From("RefreshContextMap"), Job(2), automatic: true, lines.Add, ct).AsTask();
        Assert.False(map.IsCompleted);
        Assert.Null(await gate.Enter(JobKind.From("EchoJob"), Job(3), automatic: true, lines.Add, ct));
        Assert.Equal([$"waiting for the index build of job {Job(1).Value}"], lines);
        index!.Dispose();
        using var lease = await map.WaitAsync(ct);
        Assert.NotNull(lease);
    }

    [Fact]
    public async Task Cancelling_a_pressure_wait_releases_the_turn_for_a_manual_build()
    {
        var gate = new RebuildGate(new FakeTimeProvider(), () => true);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var work = gate.Enter(JobKind.From("BuildCodeIndex"), Job(1), automatic: true, _ => { }, stop.Token).AsTask();
        Assert.False(work.IsCompleted);
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
        using var manual = await gate.Enter(JobKind.From("BuildContextMap"), Job(2), automatic: false, _ => { }, TestContext.Current.CancellationToken);
        Assert.NotNull(manual);
    }

    [Fact]
    public async Task Automatic_build_rechecks_pressure_after_thirty_seconds()
    {
        var clock = new FakeTimeProvider();
        var high = true;
        var gate = new RebuildGate(clock, () => high);
        var ct = TestContext.Current.CancellationToken;
        var work = gate.Enter(JobKind.From("ScanContextConcepts"), Job(1), automatic: true, _ => { }, ct).AsTask();
        high = false;
        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.False(work.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(1));
        using var lease = await work.WaitAsync(ct);
        Assert.NotNull(lease);
    }

    // #4977: a job that waits for the turn names the job that holds it, in the holder's own words.
    [Theory]
    [InlineData("RefreshContextMap", "BuildCodeIndex", "map build")]
    [InlineData("BuildContextMap", "EmbedCodeIndex", "map build")]
    [InlineData("BuildCodeIndex", "BuildContextMap", "index build")]
    [InlineData("ScanContextConcepts", "BuildCodeIndex", "concept scan")]
    [InlineData("EmbedCodeIndex", "ScanContextConcepts", "code index embedding")]
    [InlineData("BuildCodeIndex", "BuildCodeIndex", "index build")]
    public async Task A_job_that_waits_names_the_job_that_holds_the_turn(string holder, string waiter, string work)
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new RebuildGate(new FakeTimeProvider(), () => false);
        var lines = new List<string>();
        var held = await gate.Enter(JobKind.From(holder), Job(1), automatic: false, _ => { }, ct);
        var waiting = gate.Enter(JobKind.From(waiter), Job(2), automatic: false, lines.Add, ct).AsTask();
        Assert.False(waiting.IsCompleted);
        Assert.Equal([$"waiting for the {work} of job {Job(1).Value}"], lines);
        held!.Dispose();
        using var lease = await waiting.WaitAsync(ct);
        Assert.NotNull(lease);
    }

    // #4977: a map job behind a map job shares the turn and waits in the map build gate instead, which names the holder and lets the waiter reuse the holder's draft.
    [Theory]
    [InlineData("RefreshContextMap", "BuildContextMap")]
    [InlineData("BuildContextMap", "RefreshContextMap")]
    public async Task A_map_job_shares_the_turn_of_a_map_job_and_other_work_waits_for_both(string first, string second)
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new RebuildGate(new FakeTimeProvider(), () => false);
        var lines = new List<string>();
        var one = await gate.Enter(JobKind.From(first), Job(1), automatic: false, lines.Add, ct);
        var two = await gate.Enter(JobKind.From(second), Job(2), automatic: false, lines.Add, ct);
        Assert.Empty(lines);
        var renamed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var index = gate.Enter(JobKind.From("BuildCodeIndex"), Job(3), automatic: false, Told, ct).AsTask();
        one!.Dispose();
        await renamed.Task.WaitAsync(ct);   // the waiter looked again and found the second map job still holding the turn
        Assert.False(index.IsCompleted);
        two!.Dispose();
        using var lease = await index.WaitAsync(ct);
        Assert.Equal([$"waiting for the map build of job {Job(1).Value}", $"waiting for the map build of job {Job(2).Value}"], lines);

        void Told(string line)
        {
            lines.Add(line);
            if (lines.Count == 2)
            {
                renamed.SetResult();
            }
        }
    }

    [Fact]
    public async Task Map_jobs_behind_other_work_wait_and_share_the_turn_when_it_leaves()
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new RebuildGate(new FakeTimeProvider(), () => false);
        var lines = new List<string>();
        var index = await gate.Enter(JobKind.From("BuildCodeIndex"), Job(1), automatic: false, lines.Add, ct);
        var refresh = gate.Enter(JobKind.From("RefreshContextMap"), Job(2), automatic: false, lines.Add, ct).AsTask();
        var build = gate.Enter(JobKind.From("BuildContextMap"), Job(3), automatic: false, lines.Add, ct).AsTask();
        Assert.False(refresh.IsCompleted || build.IsCompleted);
        index!.Dispose();
        using var first = await refresh.WaitAsync(ct);
        using var second = await build.WaitAsync(ct);
        Assert.Equal(2, lines.Count(l => l == $"waiting for the index build of job {Job(1).Value}"));
    }

    // #5039: a lease frees its own turn and nothing else, however often it is disposed. The second turn is the same job's on purpose:
    // a release counted per call, or one that removes the holder by job id, would let the third job in.
    [Fact]
    public async Task A_lease_disposed_again_does_not_free_the_turn_of_the_next_holder()
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new RebuildGate(new FakeTimeProvider(), () => false);
        var lines = new List<string>();
        var first = await gate.Enter(JobKind.From("BuildCodeIndex"), Job(1), automatic: false, lines.Add, ct);
        first!.Dispose();
        first.Dispose();
        var second = await gate.Enter(JobKind.From("BuildCodeIndex"), Job(1), automatic: false, lines.Add, ct);
        first.Dispose();
        var third = gate.Enter(JobKind.From("ScanContextConcepts"), Job(2), automatic: false, lines.Add, ct).AsTask();
        Assert.False(third.IsCompleted);
        Assert.Equal([$"waiting for the index build of job {Job(1).Value}"], lines);
        second!.Dispose();
        using var lease = await third.WaitAsync(ct);
        Assert.NotNull(lease);
    }

    // #5039: a job cancelled while it waits for the turn never holds it.
    [Fact]
    public async Task A_job_cancelled_while_it_waits_never_holds_the_turn()
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new RebuildGate(new FakeTimeProvider(), () => false);
        var cancelled = new List<string>();
        var lines = new List<string>();
        var index = await gate.Enter(JobKind.From("BuildCodeIndex"), Job(1), automatic: false, _ => { }, ct);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var map = gate.Enter(JobKind.From("RefreshContextMap"), Job(2), automatic: false, cancelled.Add, stop.Token).AsTask();
        Assert.False(map.IsCompleted);
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => map);
        Assert.Equal([$"waiting for the index build of job {Job(1).Value}"], cancelled);
        var scan = gate.Enter(JobKind.From("ScanContextConcepts"), Job(3), automatic: false, lines.Add, ct).AsTask();
        Assert.False(scan.IsCompleted);
        index!.Dispose();
        using var lease = await scan.WaitAsync(ct);
        Assert.NotNull(lease);
        Assert.Equal([$"waiting for the index build of job {Job(1).Value}"], lines);

        // The turn is the scan's alone: the cancelled map job left no holder behind for another map job to share.
        var later = gate.Enter(JobKind.From("BuildContextMap"), Job(4), automatic: false, lines.Add, ct).AsTask();
        Assert.False(later.IsCompleted);
        Assert.Equal($"waiting for the concept scan of job {Job(3).Value}", lines[^1]);
        lease!.Dispose();
        using var last = await later.WaitAsync(ct);
        Assert.NotNull(last);
    }

    private static JobId Job(int n) => JobId.From("JOB-" + n.ToString("x32", System.Globalization.CultureInfo.InvariantCulture));
}
