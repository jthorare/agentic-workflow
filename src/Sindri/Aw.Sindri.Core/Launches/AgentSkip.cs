using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>An agent of the order that a start passed over.</summary>
/// <param name="Agent">The agent.</param>
/// <param name="Reason">Why, after 'is': 'not installed' or 'not signed in'.</param>
public sealed record AgentSkip(AgentId Agent, string Reason)
{
    internal static string List(IReadOnlyList<AgentSkip> skipped) => string.Join(", ", skipped.Select(static s => $"{AgentOrder.Name(s.Agent)} is {s.Reason}"));
}
