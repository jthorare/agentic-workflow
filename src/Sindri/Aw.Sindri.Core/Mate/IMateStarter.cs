using Aw.Kernel;

namespace Aw.Sindri.Core.Mate;

/// <summary>Starts the Mate's agent session (Boards PR 8): writes the Mate's folder with the MCP config that names the forwarder, mints a fresh launch secret and starts the agent there with a clean environment and no shell or file tools.</summary>
public interface IMateStarter
{
    /// <summary>Starts the session named <see cref="MateSession.Name"/>, on the last conversation or on a new one (issue 5966).</summary>
    /// <param name="forwarderPort">The forwarder's loopback port; the MCP config names it.</param>
    /// <param name="resume">The record whose conversation the agent resumes, or null to begin a new conversation on purpose.</param>
    /// <param name="choice">The agent, its model and what it is told first (issue 5696); null starts the profile's agent with its own default model.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>
    /// The record of this start, or SND-MATE-002. When <paramref name="resume"/> names no conversation this agent can resume, the agent begins a new one and the record's note says why.
    /// </returns>
    public ValueTask<Result<MateRecord>> Start(int forwarderPort, MateRecord? resume, MateChoice? choice, CancellationToken cancellationToken);
}
