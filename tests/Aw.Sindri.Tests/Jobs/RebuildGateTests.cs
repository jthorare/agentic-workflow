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
        using var gate = new RebuildGate(new FakeTimeProvider(), () => false);
        var lines = new List<string>();
        var index = await gate.Enter(JobKind.From("BuildCodeIndex"), automatic: true, lines.Add, ct);
        var map = gate.Enter(JobKind.From("RefreshContextMap"), automatic: true, lines.Add, ct).AsTask();
        Assert.False(map.IsCompleted);
        Assert.Null(await gate.Enter(JobKind.From("EchoJob"), automatic: true, lines.Add, ct));
        _ = Assert.Single(lines);
        index!.Dispose();
        using var lease = await map.WaitAsync(ct);
        Assert.NotNull(lease);
    }

    [Fact]
    public async Task Cancelling_a_pressure_wait_releases_the_turn_for_a_manual_build()
    {
        using var gate = new RebuildGate(new FakeTimeProvider(), () => true);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var work = gate.Enter(JobKind.From("BuildCodeIndex"), automatic: true, _ => { }, stop.Token).AsTask();
        Assert.False(work.IsCompleted);
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
        using var manual = await gate.Enter(JobKind.From("BuildContextMap"), automatic: false, _ => { }, TestContext.Current.CancellationToken);
        Assert.NotNull(manual);
    }

    [Fact]
    public async Task Automatic_build_rechecks_pressure_after_thirty_seconds()
    {
        var clock = new FakeTimeProvider();
        var high = true;
        using var gate = new RebuildGate(clock, () => high);
        var ct = TestContext.Current.CancellationToken;
        var work = gate.Enter(JobKind.From("ScanContextConcepts"), automatic: true, _ => { }, ct).AsTask();
        high = false;
        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.False(work.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(1));
        using var lease = await work.WaitAsync(ct);
        Assert.NotNull(lease);
    }
}
