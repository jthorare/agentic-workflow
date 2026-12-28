using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The fake against the contract.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeAgentProcessesContractTests : AgentProcessesContract
{
    private readonly FakeAgentProcesses _fake = new() { Running = ["npm run dev"] };

    public FakeAgentProcessesContractTests()
    {
        _fake.Start(10, 100);
    }

    protected override IAgentProcesses Processes => _fake;
}
