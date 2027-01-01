namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Persisted per-server approval record with pinned SHA-256 tool schema digests.</summary>
/// <param name="ServerName">Approved server name.</param>
/// <param name="ServerFingerprint">SHA-256 fingerprint of the approved server configuration.</param>
/// <param name="ApprovedAt">When the server was approved.</param>
/// <param name="PinnedTools">Approved tools keyed by tool name.</param>
public sealed record McpServerApproval(
    string ServerName,
    string ServerFingerprint,
    DateTimeOffset ApprovedAt,
    IReadOnlyDictionary<string, McpPinnedTool> PinnedTools);
