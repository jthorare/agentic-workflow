using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>The agent a start takes when nobody named one, and why the ones before it were not taken.</summary>
/// <param name="Agent">The agent.</param>
/// <param name="Skipped">The agents before it in the order that can't start here.</param>
public sealed record AgentPick(AgentId Agent, IReadOnlyList<AgentSkip> Skipped)
{
    /// <summary>Gets the plain sentence for the skipped agents, or null when none was skipped.</summary>
    public string? Why => Skipped.Count == 0 ? null : $"{AgentSkip.List(Skipped)}, so {AgentOrder.Name(Agent)} was taken.";
}
