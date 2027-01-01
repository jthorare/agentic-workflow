namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>On-disk JSON row for one pinned outbound MCP tool.</summary>
/// <param name="ToolName">Tool name.</param>
/// <param name="PinnedSchemaDigest">SHA-256 digest of the canonical inputSchema.</param>
/// <param name="ApprovedAt">When pinned.</param>
/// <param name="CanonicalOp">Optional canonical op name.</param>
internal sealed record McpPinnedToolRow(
    string ToolName,
    string PinnedSchemaDigest,
    DateTimeOffset ApprovedAt,
    string? CanonicalOp);
