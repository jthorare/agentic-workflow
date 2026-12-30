using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Port: bounded outbound stdio/HTTP MCP client that refuses unapproved servers and drifted tool schema digests.</summary>
public interface IOutboundMcpClient
{
    /// <summary>Lists tools on an explicitly approved MCP server, computing canonical SHA-256 schema digests.</summary>
    /// <param name="server">Discovered server metadata.</param>
    /// <param name="authHeader">Optional out-of-band Authorization header value.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Tool definitions and optional HTTP session header, or SND-WORKSHOP-014 if unapproved.</returns>
    public ValueTask<Result<(IReadOnlyList<McpToolDefinition> Tools, string? SessionHeader)>> ListTools(
        DiscoveredMcpServer server,
        string? authHeader,
        CancellationToken cancellationToken);

    /// <summary>Calls one pinned tool on an approved server after re-verifying its live SHA-256 schema digest (ignoring readOnlyHint).</summary>
    /// <param name="server">Discovered server metadata.</param>
    /// <param name="request">Tool call parameters.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The tool result, SND-WORKSHOP-014 if unapproved, SND-WORKSHOP-015 if unpinned, or SND-WORKSHOP-016 on schema drift.</returns>
    public ValueTask<Result<OutboundMcpCallResult>> CallPinnedTool(
        DiscoveredMcpServer server,
        OutboundMcpCallRequest request,
        CancellationToken cancellationToken);
}
