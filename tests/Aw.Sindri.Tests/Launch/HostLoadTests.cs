using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>How busy the computer is, and when that is too busy for one more agent (#7566).</summary>
[Lane(TestLane.Unit)]
public sealed class HostLoadTests
{
    private const long Mib = 1024 * 1024;
    private const long Gib = 1024 * Mib;

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SindriProfile Profile(BoardHostPressureSettings? pressure = null) => new(1, "thor", Boards: new BoardSettings { HostPressure = pressure });

    [Fact]
    public void Each_shortage_has_its_own_sentence()
    {
        string?[] said =
        [
            HostPressure.Of(new HostLoad(FreeMemory: 3 * Gib / 2), Profile()),
            HostPressure.Of(new HostLoad(SwapOutPerSecond: 40 * Mib), Profile()),
            HostPressure.Of(new HostLoad(LoadPercent: 201), Profile()),
            HostPressure.Of(new HostLoad(HeavyWaiting: 7), Profile()),
        ];

        Assert.Equal(
            [
                "Waits for memory: 1.5 GB available, 2 GB needed", "Waits for memory: the computer swaps 40 MB/s, 32 MB/s allowed",
                "Waits for the CPU: load 201%, 200% allowed", "Waits for builds: 7 wait for a slot, 6 allowed",
            ], said);
    }

    [Fact]
    public void At_the_limit_and_with_numbers_that_cannot_be_read_there_is_room()
    {
        Assert.Null(HostPressure.Of(new HostLoad(2 * Gib, 32 * Mib, 200, 6), Profile()));
        Assert.Null(HostPressure.Of(new HostLoad(), profile: null));
    }

    [Fact]
    public void A_check_set_to_zero_is_off() =>
        Assert.Null(HostPressure.Of(new HostLoad(SwapOutPerSecond: Gib, LoadPercent: 900, HeavyWaiting: 50), Profile(new BoardHostPressureSettings(0, 0, 0))));

    [Fact]
    public void A_mac_and_a_linux_computer_give_the_same_three_counters()
    {
        var mac = HostCounters.FromMac(
            "Mach Virtual Memory Statistics: (page size of 16384 bytes)\nPages free: 10.\nPages inactive: 20.\nPages purgeable: 3.\nSwapins: 9.\nSwapouts: 5.\n", "{ 20,04 24.34 30.81 }");
        var linux = HostCounters.FromLinux("MemAvailable:    8000 kB\n", "pswpin 9\npswpout 5\n", "20.04 24.34 30.81 3/900 12345\n");

        Assert.Equal(new HostCounters(33 * 16384, 5 * 16384, 20.04), mac);
        Assert.Equal(new HostCounters(8000 * 1024, 5L * Environment.SystemPageSize, 20.04), linux);
        Assert.Equal(new HostCounters(FreeMemory: null, SwappedOut: null, Load: null), HostCounters.FromMac(vmStat: null, loadAverage: null));
    }

    [Fact]
    public async Task The_swap_rate_is_what_was_written_between_two_readings()
    {
        var swapped = 100 * Mib;
        var reads = 0;
        using var reader = new HostLoadReader(_ => ValueTask.FromResult(new HostCounters(Gib, swapped + (reads++ * 10 * Mib), Load: null)), () => 3, _clock);

        var first = reader.Read(Token).AsTask();
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(new HostLoad(Gib, 10 * Mib, LoadPercent: null, 3), await first);

        // within five seconds the same answer serves every card
        Assert.Equal(10 * Mib, (await reader.Read(Token)).SwapOutPerSecond);
        Assert.Equal(2, reads);

        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(Mib, (await reader.Read(Token)).SwapOutPerSecond);
    }
}
