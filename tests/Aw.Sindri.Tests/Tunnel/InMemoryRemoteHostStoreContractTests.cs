using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Testing.Tunnel;

namespace Aw.Sindri.Tests.Tunnel;

[Lane(TestLane.Unit)]
public sealed class InMemoryRemoteHostStoreContractTests : RemoteHostStoreContract
{
    protected override IRemoteHostStore Create() => new InMemoryRemoteHostStore();

    protected override ControlEndpoint? PublishedOf(IRemoteHostStore store, SshHost host) => ((InMemoryRemoteHostStore)store).Published(host.Value);
}
