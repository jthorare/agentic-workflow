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
        var left = response.AgentsLeft is { Count: > 0 } running
            ? string.Create(CultureInfo.InvariantCulture, $"{running.Count} agent session(s) could NOT be ended and still run: {string.Join(", ", running)}") : null;
        var unseen = response.AgentsUnchecked is { Count: > 0 } unknown
            ? string.Create(CultureInfo.InvariantCulture, $"couldn't check {unknown.Count} agent session(s), tmux did not answer, so they may still run: {string.Join(", ", unknown)}") : null;
        if (left is not null || unseen is not null)
        {
            return (string.Join("; ", new[] { left, unseen }.Where(static t => t is not null)), 1);
        }

        if (response.AgentsUnconfirmed)
        {
            return ("ending the agent sessions ran out of time or failed, so some may still run; 'sindri agents' after the next start lists them", 1);
        }

        return (agents ? "the agent sessions are ended" : "agent sessions keep running; 'sindri stop --agents' ends them", 0);
    }
}
