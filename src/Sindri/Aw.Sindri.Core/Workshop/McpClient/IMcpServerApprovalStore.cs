using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Port: persists per-server outbound MCP approvals and SHA-256 tool schema digest pins.</summary>
public interface IMcpServerApprovalStore
{
    /// <summary>Reads the approval record for <paramref name="serverName"/>, or null when unapproved.</summary>
    /// <param name="serverName">Server name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The approval record or null.</returns>
    public ValueTask<Result<McpServerApproval?>> Get(string serverName, CancellationToken cancellationToken);

    /// <summary>Lists all stored server approval records.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>All stored approvals, ordered by server name.</returns>
    public ValueTask<Result<IReadOnlyList<McpServerApproval>>> List(CancellationToken cancellationToken);

    /// <summary>Records explicit human approval for <paramref name="server"/> bound to its SHA-256 fingerprint.</summary>
    /// <param name="server">The discovered server to approve.</param>
    /// <param name="approvedAt">Timestamp of approval.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The saved approval record.</returns>
    public ValueTask<Result<McpServerApproval>> ApproveServer(DiscoveredMcpServer server, DateTimeOffset approvedAt, CancellationToken cancellationToken);

    /// <summary>Pins one tool definition by its exact SHA-256 'SchemaDigest' (ignoring untrusted 'ReadOnlyHint').</summary>
    /// <param name="serverName">Approved server name.</param>
    /// <param name="tool">Tool definition whose schema digest is pinned.</param>
    /// <param name="approvedAt">Timestamp of pinning.</param>
    /// <param name="canonicalOp">Optional canonical observability op binding.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The updated server approval or SND-WORKSHOP-012 if the server is not approved.</returns>
    public ValueTask<Result<McpServerApproval>> PinTool(string serverName, McpToolDefinition tool, DateTimeOffset approvedAt, string? canonicalOp, CancellationToken cancellationToken);

    /// <summary>Revokes approval for <paramref name="serverName"/>.</summary>
    /// <param name="serverName">Server name to revoke.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit on success.</returns>
    public ValueTask<Result<Unit>> Revoke(string serverName, CancellationToken cancellationToken);
}
