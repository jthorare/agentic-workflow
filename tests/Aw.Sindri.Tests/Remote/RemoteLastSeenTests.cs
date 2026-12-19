using Aw.Kernel.Testing;
using Aw.Sindri.Host.Remote;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>The last-seen write is throttled per device (issue 5561): one ledger write a minute however many requests and sockets a device opens.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteLastSeenTests
{
    [Fact]
    public void A_device_is_due_once_a_minute_and_each_device_has_its_own_minute()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var seen = new RemoteLastSeen(clock);
        var (phone, laptop) = (Aw.Sindri.Core.Remote.DeviceId.From("dev_" + new string('1', 32)), Aw.Sindri.Core.Remote.DeviceId.From("dev_" + new string('2', 32)));
        var minute = TimeSpan.FromMinutes(1);

        var first = seen.Due(phone, minute);
        var burst = Enumerable.Range(0, 100).Select(_ => seen.Due(phone, minute)).ToArray();
        var other = seen.Due(laptop, minute);
        clock.Advance(TimeSpan.FromSeconds(59));
        var early = seen.Due(phone, minute);
        clock.Advance(TimeSpan.FromSeconds(1));
        var later = seen.Due(phone, minute);

        Assert.True(first);
        Assert.All(burst, static due => Assert.False(due));
        Assert.True(other);
        Assert.False(early);
        Assert.True(later);
    }
}
