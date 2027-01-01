using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Mate;

/// <summary>What the Mate is started on (issue 5696).</summary>
/// <param name="Agent">The agent.</param>
/// <param name="Model">The model its flag gets; null leaves the agent's own default.</param>
/// <param name="Effort">How hard the model thinks, as the agent's flag takes it; null leaves the default.</param>
/// <param name="Picked">True when a person picked the agent. Then a new conversation starts on it too.</param>
public sealed record MateChoice(AgentId Agent, string? Model = null, string? Effort = null, bool Picked = false)
{
    /// <summary>What the agent before it leaves for this one to read; null when no other agent was the Mate before it. It never goes on a command line.</summary>
    public string? Handoff { get; init; }
}
