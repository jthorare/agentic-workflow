using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>The card's own agent was stopped, at rest, because a workflow step needed its place. Its conversation can go on.</summary>
/// <param name="Card">The card.</param>
/// <param name="Launch">The agent's launch.</param>
/// <param name="Run">The workflow run whose step took the place.</param>
public sealed record BoardCardAgentStopped(BoardCardId Card, string Launch, string Run);
