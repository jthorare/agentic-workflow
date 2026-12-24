using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>Binds <see cref="FakeCommandGatePort"/> to <see cref="CommandGatePortContract"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeCommandGatePortContractTests : CommandGatePortContract
{
    protected override ICommandGatePort CreateContractPort() => new FakeCommandGatePort();
}
