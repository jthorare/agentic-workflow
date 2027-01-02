using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Testing.Sandbox;

/// <summary>Fixed host facts, and folders named after the process's id.</summary>
public sealed class FakeProcessSandboxInputs : IProcessSandboxInputs
{
    /// <inheritdoc/>
    public SandboxHostFacts Host() => SandboxRequests.Host;

    /// <inheritdoc/>
    public string RunAreaFor(LaunchId launch) => Host().SindriHome + "/launch/areas/" + launch.Value;

    /// <inheritdoc/>
    public SandboxNetFacts NetFor(LaunchId launch) => new("/net/" + launch.Value, SindriPort: 7480, ProxyPort: 3128);
}
