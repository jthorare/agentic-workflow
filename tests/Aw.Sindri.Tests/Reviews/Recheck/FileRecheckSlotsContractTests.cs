using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews.Recheck;
using Aw.Sindri.Infrastructure.Reviews.Recheck;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Recheck;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Reviews.Recheck;

/// <summary>The file-backed recheck slots hold to the store contract; each store is a fresh instance over the same home.</summary>
[Lane(TestLane.Integration)]
public sealed class FileRecheckSlotsContractTests : RecheckSlotsContract, IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    protected override IRecheckSlots Create() => new FileRecheckSlots(new FakeSindriHome(_home.Path));
}
