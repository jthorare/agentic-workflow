namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Arguments for calling one pinned tool on an approved outbound MCP server.</summary>
/// <param name="ToolName">Name of the pinned tool to invoke.</param>
/// <param name="ArgumentsJson">JSON object string passed as tool arguments.</param>
/// <param name="SessionHeader">Optional Mcp-Session-Id value for HTTP servers.</param>
/// <param name="AuthHeader">Optional out-of-band Authorization header value (never persisted).</param>
/// <param name="Timeout">Optional call timeout override.</param>
public sealed record OutboundMcpCallRequest(
    string ToolName,
    string ArgumentsJson = "{}",
    string? SessionHeader = null,
    string? AuthHeader = null,
    TimeSpan? Timeout = null);
