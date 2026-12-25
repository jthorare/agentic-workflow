using System.Globalization;
using Aw.Sindri.Features.StopProcess;

namespace Aw.Sindri.Host.Commands;

/// <summary>What 'sindri stop' says about the agent sessions (issue 6025). It never says that all ended when one is left or nobody knows.</summary>
internal static class StopText
{
    /// <summary>The clause after "stopped (...)", and the exit code: 1 when a session that should have ended is left or unconfirmed.</summary>
    /// <param name="agents">True for 'sindri stop --agents'.</param>
    /// <param name="response">What the stop answered.</param>
    /// <returns>The text and the exit code.</returns>
    internal static (string Text, int Code) Sessions(bool agents, StopProcessResponse response)
    {
        if (response.AgentsLeft is { Count: > 0 } left)
        {
            return (string.Create(CultureInfo.InvariantCulture, $"{left.Count} agent session(s) could NOT be ended and still run: {string.Join(", ", left)}"), 1);
        }

        if (response.AgentsUnconfirmed)
        {
            return ("ending the agent sessions ran out of time or failed, so some may still run; 'sindri agents' after the next start lists them", 1);
        }

        return (agents ? "the agent sessions are ended" : "agent sessions keep running; 'sindri stop --agents' ends them", 0);
    }
}
