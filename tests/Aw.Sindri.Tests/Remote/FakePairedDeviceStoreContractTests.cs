using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>The pairing and revoke contract against the in-memory store.</summary>
[Lane(TestLane.Unit)]
public sealed class FakePairedDeviceStoreContractTests : PairedDeviceStoreContract
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    protected override IPairedDeviceStore Create() => new FakePairedDeviceStore(_clock);

    protected override void Advance(TimeSpan by) => _clock.Advance(by);
}
