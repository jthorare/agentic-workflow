using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeLanes;

/// <summary>The in-memory owner-answer write against the contract.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeMetaOwnerAnswererContractTests : MetaOwnerAnswererContract
{
    protected override IMetaOwnerAnswerer Create() => new FakeMetaOwnerAnswerer();
}
