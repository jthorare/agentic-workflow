using Aw.Kernel;

namespace Aw.Workshop.Core.McpClient;

/// <summary>Enforces pre-spawn server approval and SHA-256 tool schema digest pinning, ignoring untrusted readOnlyHint annotations.</summary>
public static class OutboundMcpPolicy
{
    /// <summary>Verifies that <paramref name="server"/> has an approval matching its live fingerprint before any spawn or connection.</summary>
    /// <param name="server">Candidate server.</param>
    /// <param name="approval">Stored approval record, or null if none.</param>
    /// <returns>The verified approval or SND-WORKSHOP-014.</returns>
    public static Result<McpServerApproval> VerifyServerApproved(DiscoveredMcpServer server, McpServerApproval? approval)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (approval is null || server.State == McpServerState.Revoked)
        {
            return WorkshopErrors.WorkshopMcpUnapproved.With($"MCP server '{server.Name}' requires explicit approval before spawning or connecting");
        }

        var expected = McpServerFingerprint.Compute(server);
        if (string.IsNullOrEmpty(approval.ServerFingerprint) || !string.Equals(approval.ServerFingerprint, expected, StringComparison.Ordinal))
        {
            return WorkshopErrors.WorkshopMcpUnapproved.With($"MCP server '{server.Name}' configuration changed since approval (re-approval required)");
        }

        return approval;
    }

    /// <summary>Verifies that <paramref name="liveTool"/> is pinned in <paramref name="approval"/> with an identical SHA-256 schema digest; ignores 'ReadOnlyHint'.</summary>
    /// <param name="liveTool">Live tool definition from the server.</param>
    /// <param name="approval">Verified server approval.</param>
    /// <returns>The pinned tool record, SND-WORKSHOP-015 if unpinned, or SND-WORKSHOP-016 if schema digest drifted.</returns>
    public static Result<McpPinnedTool> VerifyToolPinned(McpToolDefinition liveTool, McpServerApproval approval)
    {
        ArgumentNullException.ThrowIfNull(liveTool);
        ArgumentNullException.ThrowIfNull(approval);
        if (!approval.PinnedTools.TryGetValue(liveTool.Name, out var pinned) || string.IsNullOrEmpty(pinned.PinnedSchemaDigest))
        {
            // why: ReadOnlyHint is untrusted metadata from the remote server and must never bypass explicit pinning
            return WorkshopErrors.WorkshopMcpToolUnpinned.With(
                $"MCP tool '{liveTool.Name}' on '{approval.ServerName}' is not pinned (readOnlyHint is ignored)");
        }

        if (!string.Equals(pinned.PinnedSchemaDigest, liveTool.SchemaDigest, StringComparison.Ordinal))
        {
            return WorkshopErrors.WorkshopMcpSchemaDrift.With(
                $"MCP tool '{liveTool.Name}' on '{approval.ServerName}' schema_digest drifted from pinned approval");
        }

        return pinned;
    }
}
