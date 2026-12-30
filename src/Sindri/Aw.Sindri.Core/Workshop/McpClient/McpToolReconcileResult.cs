namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Result of reconciling fresh MCP tool definitions against pinned digests.</summary>
/// <param name="Tools">Reconciled tool states.</param>
/// <param name="DriftedTools">Names of previously pinned tools whose schema digest drifted.</param>
public sealed record McpToolReconcileResult(
    IReadOnlyList<McpToolReconcileItem> Tools,
    IReadOnlyList<string> DriftedTools);
