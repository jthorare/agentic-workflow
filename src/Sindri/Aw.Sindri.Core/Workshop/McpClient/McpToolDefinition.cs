namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>One tool definition returned by an outbound MCP server's tools/list.</summary>
/// <param name="Name">Tool name.</param>
/// <param name="Description">Tool description text.</param>
/// <param name="SchemaDigest">SHA-256 hex digest of the canonicalized inputSchema.</param>
/// <param name="ReadOnlyHint">Server-supplied readOnlyHint annotation (untrusted display metadata only; never grants approval).</param>
public sealed record McpToolDefinition(
    string Name,
    string Description,
    string SchemaDigest,
    bool ReadOnlyHint = false);
