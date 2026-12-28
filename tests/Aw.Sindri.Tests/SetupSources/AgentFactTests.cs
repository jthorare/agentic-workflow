using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Tests.SetupSources;

/// <summary>The setup list's agent step (L21): it is done once an agent can start here, and setup writes no agent into the profile.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentFactTests : IAsyncDisposable
{
    private readonly SetupFactsRig _rig = new();

    public ValueTask DisposeAsync() => _rig.DisposeAsync();

    [Theory]
    [InlineData(true, "Antigravity")]
    [InlineData(false, null)]
    public async Task The_agent_is_the_first_of_the_order_that_can_start_here_and_never_the_target(bool installed, string? expected)
    {
        var loaded = SetupFactsRig.ProfileWithRepos();
        _rig.Profiles.Live = loaded with { Profile = loaded.Profile with { Workflow = new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From("codex"))) } };
        _rig.StartChecks.Installed = installed;

        var fact = await _rig.Facts.Agent(TestContext.Current.CancellationToken);

        Assert.True(fact.IsSuccess);
        Assert.Equal(expected, fact.Value.Target);
    }
}
