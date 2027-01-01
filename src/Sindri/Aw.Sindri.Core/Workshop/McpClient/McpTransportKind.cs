namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Transport kind for an outbound repository MCP server.</summary>
public enum McpTransportKind
{
    /// <summary>Bounded stdio JSON-RPC subprocess.</summary>
    Stdio = 0,

    /// <summary>Streamable HTTP JSON-RPC endpoint (no redirects).</summary>
    Http = 1,
}
