using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Only low memory delays a workflow's start, never a count of agents (#6342).</summary>
[Lane(TestLane.Unit)]
public sealed class MemoryHoldTests
{
    private const long Gib = 1024L * 1024 * 1024;

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private long? _available = 8 * Gib;
    private long _needed = 2 * Gib;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static LaunchId Launch(int n) => LaunchId.From("LCH-" + n.ToString("x32", System.Globalization.CultureInfo.InvariantCulture));

    private MemoryHold Hold() => new(_ => ValueTask.FromResult(_available), _ => ValueTask.FromResult(_needed), _clock);

    [Fact]
    public async Task Ten_starts_side_by_side_all_go_with_enough_memory()
    {
        var hold = Hold();

        for (var n = 1; n <= 10; n++)
        {
            Assert.Null(await hold.Ask(Launch(n), Token));
        }
    }

    [Fact]
    public async Task A_start_with_low_memory_waits_and_says_how_much()
    {
        _available = Gib + (Gib / 2);

        var waits = await Hold().Ask(Launch(1), Token);

        Assert.Equal(SindriErrors.LaunchSessionWait.Code, waits?.Code);
        Assert.Equal("Waits for memory: 1.5 GB available, 2 GB needed. It starts by itself.", waits?.Message);
    }

    [Fact]
    public async Task Waiting_starts_go_one_at_a_time_oldest_first_a_minute_apart()
    {
        var hold = Hold();
        _available = Gib;
        Assert.NotNull(await hold.Ask(Launch(1), Token));
        Assert.NotNull(await hold.Ask(Launch(2), Token));
        _available = 8 * Gib;

        Assert.NotNull(await hold.Ask(Launch(2), Token));   // not before the older one
        Assert.Null(await hold.Ask(Launch(1), Token));
        _clock.Advance(TimeSpan.FromSeconds(59));
        Assert.NotNull(await hold.Ask(Launch(2), Token));   // the first agent is still growing
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(await hold.Ask(Launch(2), Token));
    }

    [Fact]
    public async Task A_waiting_start_that_stopped_asking_does_not_block_the_next()
    {
        var hold = Hold();
        _available = Gib;
        Assert.NotNull(await hold.Ask(Launch(1), Token));
        _clock.Advance(TimeSpan.FromMinutes(2));
        Assert.NotNull(await hold.Ask(Launch(2), Token));
        _clock.Advance(TimeSpan.FromMinutes(2));   // the first was cancelled: four minutes without asking
        _available = 8 * Gib;

        Assert.Null(await hold.Ask(Launch(2), Token));
    }

    [Theory]
    [InlineData(0L, 1L)]
    [InlineData(2L, null)]
    public async Task A_brake_set_to_zero_or_memory_that_cannot_be_read_holds_nothing(long needed, long? available)
    {
        (_needed, _available) = (needed * Gib, available);

        Assert.Null(await Hold().Ask(Launch(1), Token));
    }

    [Fact]
    public void Linux_counts_what_is_available_not_what_is_free() =>
        Assert.Equal(8_000_000L * 1024, FreeMemory.FromMemInfo("MemTotal:       32000000 kB\nMemFree:          500000 kB\nMemAvailable:    8000000 kB\n"));

    [Fact]
    public void A_mac_counts_free_inactive_and_purgeable_pages()
    {
        const string recorded = """
            Mach Virtual Memory Statistics: (page size of 16384 bytes)
            Pages free:                               10000.
            Pages active:                            400000.
            Pages inactive:                           20000.
            Pages speculative:                         5000.
            Pages wired down:                        100000.
            Pages purgeable:                           3000.
            """;

        Assert.Equal(33_000L * 16384, FreeMemory.FromVmStat(recorded));
        Assert.Null(FreeMemory.FromVmStat("something else"));
    }
}
