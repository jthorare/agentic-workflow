using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Confinement;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Sandbox;
using Aw.Sindri.Tests.Sandbox.Bubblewrap;

namespace Aw.Sindri.Tests.Sandbox.Launch;

/// <summary>The facts a launch uses pass the contract of the processes that are no launch.</summary>
[Lane(TestLane.Integration)]
public sealed class LinuxProcessSandboxInputsContractTests : ProcessSandboxInputsContract
{
    /// <inheritdoc/>
    protected override IProcessSandboxInputs Create() => new LinuxSandboxLaunchInputs(
        new LauncherOptions("/real/home"), new AgentCatalog([]), new FakeProcesses(), static () => SandboxRequests.Host,
        static () => new ControlEndpoint(new Uri("http://127.0.0.1:7480/"), Pid: 1, Epoch: 1));
}
