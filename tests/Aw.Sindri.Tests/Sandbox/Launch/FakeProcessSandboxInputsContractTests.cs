using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Testing.Sandbox;

namespace Aw.Sindri.Tests.Sandbox.Launch;

/// <summary>The fake passes the contract.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeProcessSandboxInputsContractTests : ProcessSandboxInputsContract
{
    /// <inheritdoc/>
    protected override IProcessSandboxInputs Create() => new FakeProcessSandboxInputs();
}
