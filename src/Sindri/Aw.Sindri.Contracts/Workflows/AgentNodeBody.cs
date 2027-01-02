namespace Aw.Sindri.Contracts.Workflows;

/// <summary>The body of a take over or hand back call.</summary>
/// <param name="ItemIndex">The item of a for_each node, 0 for a node that runs once.</param>
public sealed record AgentNodeBody(int ItemIndex);
