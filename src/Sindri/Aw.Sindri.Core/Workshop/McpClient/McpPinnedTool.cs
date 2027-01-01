namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>One pinned tool approval binding a tool name to its exact SHA-256 schema digest.</summary>
/// <param name="ToolName">Approved tool name.</param>
/// <param name="PinnedSchemaDigest">SHA-256 hex digest of the approved inputSchema.</param>
/// <param name="ApprovedAt">When the tool was pinned.</param>
/// <param name="CanonicalOp">Optional declarative canonical observability op (for example 'trace.by_id').</param>
public sealed record McpPinnedTool(
    string ToolName,
    string PinnedSchemaDigest,
    DateTimeOffset ApprovedAt,
    string? CanonicalOp = null);
