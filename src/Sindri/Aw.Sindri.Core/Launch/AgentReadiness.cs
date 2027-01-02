using Aw.Kernel;

namespace Aw.Sindri.Core.Launch;

/// <summary>Whether an agent can run for the owner here (agents spec §15.4, SND-AGENT-013).</summary>
/// <param name="Installed">True when its executable is on PATH.</param>
/// <param name="SignedIn">True when the agent has a credential (its sign-in variable or its own login file).</param>
/// <param name="SignInCommand">What the owner runs to fix it ('claude' for Claude Code, 'codex login' for Codex); a sentence for an entry Sindri has no command for.</param>
public sealed record AgentReadiness(bool Installed, bool SignedIn, string SignInCommand)
{
    /// <summary>Why the agent can't start.</summary>
    /// <param name="agent">The agent.</param>
    /// <returns>SND-AGENT-013 with the command that fixes it, or null when it can start.</returns>
    public Error? Refusal(AgentEntry agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        return Installed && SignedIn
            ? null
            : SindriErrors.AgentNotReady.With($"{agent.Label} is {(Installed ? "not signed in" : "not installed")} (fix: {SignInCommand})");
    }
}
