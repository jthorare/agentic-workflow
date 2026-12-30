namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>On-disk JSON row for one approved outbound MCP server.</summary>
/// <param name="ServerName">Server name.</param>
/// <param name="ServerFingerprint">SHA-256 fingerprint of the approved config.</param>
/// <param name="ApprovedAt">When approved.</param>
/// <param name="PinnedTools">Pinned tool definitions.</param>
internal sealed record McpApprovalRow(
    string ServerName,
    string ServerFingerprint,
    DateTimeOffset ApprovedAt,
    IReadOnlyList<McpPinnedToolRow> PinnedTools);
