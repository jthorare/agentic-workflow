using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>Port: what a sandboxed process that is no agent launch (a toolkit, a Code node) needs to know about this computer.</summary>
public interface IProcessSandboxInputs
{
    /// <summary>The host facts the plan builder reads, new each time.</summary>
    /// <returns>The facts.</returns>
    public SandboxHostFacts Host();

    /// <summary>The private folder of one process.</summary>
    /// <param name="launch">The process's id.</param>
    /// <returns>The absolute path. Two ids never share one.</returns>
    public string RunAreaFor(LaunchId launch);

    /// <summary>The socket folder and the ports of one process's network.</summary>
    /// <param name="launch">The process's id.</param>
    /// <returns>The facts. Two ids never share a socket folder.</returns>
    public SandboxNetFacts NetFor(LaunchId launch);
}
