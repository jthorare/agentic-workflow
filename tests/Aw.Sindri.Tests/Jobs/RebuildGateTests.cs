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
    public async Task A_map_job_behind_other_work_waits_and_a_released_lease_frees_the_turn_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new RebuildGate(new FakeTimeProvider(), () => false);
        var lines = new List<string>();
        var index = await gate.Enter(JobKind.From("BuildCodeIndex"), Job(1), automatic: false, lines.Add, ct);
        var refresh = gate.Enter(JobKind.From("RefreshContextMap"), Job(2), automatic: false, lines.Add, ct).AsTask();
        var build = gate.Enter(JobKind.From("BuildContextMap"), Job(3), automatic: false, lines.Add, ct).AsTask();
        Assert.False(refresh.IsCompleted || build.IsCompleted);
        index!.Dispose();
        index.Dispose();
        using var first = await refresh.WaitAsync(ct);
        using var second = await build.WaitAsync(ct);
        Assert.Equal(2, lines.Count(l => l == $"waiting for the index build of job {Job(1).Value}"));
    }

    private static JobId Job(int n) => JobId.From("JOB-" + n.ToString("x32", System.Globalization.CultureInfo.InvariantCulture));
}
