using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>Binds the live <see cref="ProcessCommandGateRunner"/> to <see cref="CommandGatePortContract"/>: it starts real processes.</summary>
[Lane(TestLane.Integration)]
public sealed class ProcessCommandGateRunnerContractTests : CommandGatePortContract
{
    protected override ICommandGatePort CreateContractPort() => new ProcessCommandGateRunner(new ProcessToolRunner());
}
