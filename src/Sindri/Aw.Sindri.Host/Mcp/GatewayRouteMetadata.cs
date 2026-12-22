namespace Aw.Sindri.Host.Mcp;

/// <summary>Marks the gateway's MapMcp route, so its bearer middleware finds it the way routing does (any casing, a trailing slash). It is never on the plain MCP route.</summary>
internal sealed class GatewayRouteMetadata
{
    /// <summary>The one instance.</summary>
    internal static GatewayRouteMetadata Instance { get; } = new();

    private GatewayRouteMetadata()
    {
    }
}
