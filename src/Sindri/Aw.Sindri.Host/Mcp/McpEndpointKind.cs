namespace Aw.Sindri.Host.Mcp;

/// <summary>The MCP endpoints Sindri serves on one host.</summary>
internal enum McpEndpointKind
{
    /// <summary>/sindri/mcp: every tool, for a registered agent session.</summary>
    Sindri,

    /// <summary>/sindri/mate/mcp: the Centralized Mate, every Sindri tool, opened only by the Mate launch's secret.</summary>
    Mate,
}
