using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews.Recheck;
using Aw.Sindri.Testing.Recheck;

namespace Aw.Sindri.Tests.Reviews.Recheck;

/// <summary>The in-memory recheck slots hold to the store contract.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeRecheckSlotsContractTests : RecheckSlotsContract
{
    private readonly FakeRecheckSlots _slots = new();

    protected override IRecheckSlots Create() => _slots;
}
