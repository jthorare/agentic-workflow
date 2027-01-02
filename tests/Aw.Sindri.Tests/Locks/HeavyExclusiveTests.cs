using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Tests.Locks;

/// <summary>The barrier of a benchmark (specs/tla/HeavyExclusive). scripts/tests/heavy-exclusive.test.sh checks the heavy wrapper's side.</summary>
[Lane(TestLane.Integration)]
public sealed class HeavyExclusiveTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-heavy-exclusive-").FullName;

    private string Locks => Path.Combine(_root, "locks");

    private string Barrier => Path.Combine(Locks, DirectoryHeavySlots.Barrier);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task While_a_benchmark_is_measured_no_job_and_no_second_benchmark_starts()
    {
        var slots = Slots();

        var barrier = (await Exclusive(slots)).Lease!;
        Assert.Null((await slots.Take("job", TimeSpan.Zero, waiting: null, Token)).Value.Lease);
        Assert.Null((await Exclusive(slots)).Lease);
        await barrier.DisposeAsync();

        Assert.False(Directory.Exists(Barrier));
        await using var job = (await slots.Take("job", TimeSpan.Zero, waiting: null, Token)).Value.Lease!;
        Assert.NotNull(job);
    }

    [Theory]
    [InlineData("heavy-job.lock")]
    [InlineData("heavy-job.lock.2")]
    [InlineData("heavy-light.lock")]
    [InlineData("heavy-light.lock.3")]
    [InlineData("heavy-class-dotnet-build.lock")]
    public async Task A_benchmark_waits_for_the_jobs_of_every_pool_and_takes_its_barrier_down_when_it_gives_up(string slot)
    {
        _ = Directory.CreateDirectory(Path.Combine(Locks, slot));
        var owner = Path.Combine(Locks, slot, "owner");
        await File.WriteAllTextAsync(owner, string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId} session=1 dotnet build\n"), Token);

        var busy = await Exclusive(Slots());
        Assert.Null(busy.Lease);
        Assert.Contains("dotnet build", busy.Busy, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Barrier));

        await File.WriteAllTextAsync(owner, "999999 session=1 dotnet build\n", Token);
        await using var barrier = (await Exclusive(Slots())).Lease!;
        Assert.NotNull(barrier);
    }

    [Fact]
    public async Task A_job_whose_wrapper_was_killed_still_counts()
    {
        _ = Directory.CreateDirectory(Path.Combine(Locks, "heavy-light.lock"));
        await File.WriteAllTextAsync(Path.Combine(Locks, "heavy-light.lock", "owner"), "999999 session=1 dotnet build\n", Token);
        using var job = Process.Start(new ProcessStartInfo("bash", ["-c", "set -m; sleep 60 & echo $!; wait"]) { RedirectStandardOutput = true, UseShellExecute = false })!;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(Locks, "heavy-light.lock.job"), await job.StandardOutput.ReadLineAsync(Token) + "\n", Token);

            Assert.Null((await Exclusive(Slots())).Lease);
        }
        finally
        {
            job.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public async Task A_merge_gate_goes_first_and_a_benchmark_inside_a_heavy_job_is_refused()
    {
        _ = Directory.CreateDirectory(Path.Combine(Locks, "heavy-wait"));
        var wait = Path.Combine(Locks, "heavy-wait", "1");
        await File.WriteAllTextAsync(wait, $$"""{"pid":{{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}},"lock":"box-wide","meta":1}""", Token);
        Assert.Contains("merge gate", (await Exclusive(Slots())).Busy, StringComparison.Ordinal);
        File.Delete(wait);

        Assert.Contains("merge gate", (await Exclusive(Slots(reserve: 1))).Busy, StringComparison.Ordinal);
        Assert.Null((await Exclusive(Slots(held: true))).Lease);
        Assert.False(Directory.Exists(Barrier));
    }

    [Fact]
    public async Task The_barrier_of_a_process_that_died_keeps_nobody_out()
    {
        _ = Directory.CreateDirectory(Barrier);
        await File.WriteAllTextAsync(Path.Combine(Barrier, "owner"), "999999 2027-01-02T00:00:00Z sindri proof benchmark\n", Token);

        await using var job = (await Slots().Take("job", TimeSpan.Zero, waiting: null, Token)).Value.Lease!;

        Assert.NotNull(job);
        Assert.False(Directory.Exists(Barrier));
    }

    private DirectoryHeavySlots Slots(bool held = false, int reserve = 0) =>
        new(new HeavyLockSettings(Path.Combine(Locks, "heavy-job.lock"), 2, held) { LiveReserve = most => Math.Min(reserve, most - 1) }, TimeProvider.System);

    private static async Task<Core.Locks.HeavySlotTaken> Exclusive(DirectoryHeavySlots slots) =>
        (await slots.TakeExclusive("sindri proof benchmark", TimeSpan.Zero, waiting: null, Token)).Value;
}
