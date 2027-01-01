namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Result of invoking one pinned tool on an approved outbound MCP server.</summary>
/// <param name="ToolName">Name of the tool that ran.</param>
/// <param name="ContentText">Concatenated text content returned by the tool.</param>
/// <param name="StructuredJson">Optional structuredContent raw JSON returned by the tool.</param>
/// <param name="SessionHeader">Updated Mcp-Session-Id returned by HTTP servers, if any.</param>
public sealed record OutboundMcpCallResult(
    string ToolName,
    string ContentText,
    string? StructuredJson = null,
    string? SessionHeader = null);
