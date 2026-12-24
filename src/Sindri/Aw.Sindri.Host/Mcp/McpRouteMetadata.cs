namespace Aw.Sindri.Host.Mcp;

/// <summary>Marks the routes MapMcp adds, so the MCP middleware finds them the way routing does (any casing, a trailing slash). <see cref="Kind"/> says which endpoint it is.</summary>
internal sealed class McpRouteMetadata
{
    /// <summary>The ordinary endpoint, /sindri/mcp.</summary>
    internal static McpRouteMetadata Instance { get; } = new(McpEndpointKind.Sindri);

    /// <summary>The Centralized Mate's endpoint, /sindri/mate/mcp (Boards PR 8).</summary>
    internal static McpRouteMetadata Mate { get; } = new(McpEndpointKind.Mate);

    private McpRouteMetadata(McpEndpointKind kind)
    {
        Kind = kind;
    }

    /// <summary>Which endpoint this route is.</summary>
    internal McpEndpointKind Kind { get; }
}
