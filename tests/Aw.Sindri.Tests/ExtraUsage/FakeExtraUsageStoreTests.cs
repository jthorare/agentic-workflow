using Aw.Kernel.Testing;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Testing.Billing;

namespace Aw.Sindri.Tests.ExtraUsage;

[Lane(TestLane.Unit)]
public sealed class FakeExtraUsageStoreTests : ExtraUsageStoreContract
{
    protected override Task<IExtraUsageStore> Create() => Task.FromResult<IExtraUsageStore>(new FakeExtraUsageStore());
}
