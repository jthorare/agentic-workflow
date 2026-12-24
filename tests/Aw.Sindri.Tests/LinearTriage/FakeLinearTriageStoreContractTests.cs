using Aw.Kernel.Testing;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.LinearTriage;

/// <summary>Runs <see cref="LinearTriageStoreContractTests"/> against the canonical in-memory <see cref="FakeLinearTriageStore"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeLinearTriageStoreContractTests : LinearTriageStoreContractTests
{
    protected override ILinearTriageStore Create() => new FakeLinearTriageStore();
}
