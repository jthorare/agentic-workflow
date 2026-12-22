using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Mate;

/// <summary>Starts the Mate's agent session (Boards PR 8): writes the Mate's folder with the MCP config that names the forwarder, mints a fresh launch secret and starts the agent there with a clean environment and no shell or file tools.</summary>
public interface IMateStarter
{
    /// <summary>Starts the session named <see cref="MateSession.Name"/>.</summary>
    /// <param name="forwarderPort">The forwarder's loopback port; the MCP config names it.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The started session, or SND-MATE-002.</returns>
    public ValueTask<Result<HostRef>> Start(int forwarderPort, CancellationToken cancellationToken);
}
