namespace Aw.Sindri.Contracts.Routes;

/// <summary>Names the endpoint a request record is for. It is data for the client generator; nothing reads it at run time.</summary>
/// <param name="method">The HTTP method, such as "GET".</param>
/// <param name="route">The route template, a <see cref="SindriRoutes"/> constant.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class SindriEndpointAttribute(string method, string route) : Attribute
{
    /// <summary>The HTTP method.</summary>
    public string Method { get; } = method;

    /// <summary>The route template.</summary>
    public string Route { get; } = route;
}
