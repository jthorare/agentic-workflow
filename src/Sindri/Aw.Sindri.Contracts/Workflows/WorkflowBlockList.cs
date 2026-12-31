namespace Aw.Sindri.Contracts.Workflows;

/// <summary>GET /sindri/workflows/blocks: the block types, grouped as the picker shows them.</summary>
/// <param name="Groups">The groups, in the order served.</param>
public sealed record WorkflowBlockList(IReadOnlyList<WorkflowBlockGroup> Groups);
