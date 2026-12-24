using Aw.Kernel.Testing;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Missions;

[Lane(TestLane.Unit)]
public sealed class FakeMissionStoreContractTests : MissionStoreContract
{
    protected override IMissionStore Create() => new FakeMissionStore();
}
