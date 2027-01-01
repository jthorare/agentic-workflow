namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>One tool after reconciling fresh tools/list output against stored pinned schema digests.</summary>
/// <param name="Tool">The fresh tool definition.</param>
/// <param name="Approved">True only when pinned and the live schema digest still matches the pinned digest.</param>
/// <param name="Stale">True when the tool was previously pinned but its schema digest drifted.</param>
/// <param name="PinnedSchemaDigest">Previously pinned SHA-256 digest, or null when never pinned.</param>
public sealed record McpToolReconcileItem(
    McpToolDefinition Tool,
    bool Approved,
    bool Stale,
    string? PinnedSchemaDigest);
