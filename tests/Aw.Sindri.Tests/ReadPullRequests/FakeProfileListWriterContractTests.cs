using Aw.Kernel.Testing;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.ReadPullRequests;

[Lane(TestLane.Unit)]
public sealed class FakeProfileListWriterContractTests : ProfileListWriterContract
{
    protected override IProfileListWriter Create() => new FakeProfileListWriter();
}
