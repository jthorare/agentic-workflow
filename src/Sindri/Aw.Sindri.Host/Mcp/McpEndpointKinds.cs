namespace Aw.Sindri.Host.Mcp;

/// <summary>Which MCP endpoint the current request came in on, read from the route the framework matched (never from a header a caller could set).</summary>
internal static class McpEndpointKinds
{
    /// <summary>The kind of the request's endpoint; <see cref="McpEndpointKind.Sindri"/> when there is no HTTP context.</summary>
    /// <param name="services">The request's services.</param>
    /// <returns>The kind.</returns>
    internal static McpEndpointKind Of(IServiceProvider services) =>
        services.GetService<IHttpContextAccessor>()?.HttpContext?.GetEndpoint()?.Metadata.GetMetadata<McpRouteMetadata>()?.Kind ?? McpEndpointKind.Sindri;
}
