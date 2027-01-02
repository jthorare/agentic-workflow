namespace Aw.Sindri.Host.Endpoints;

/// <summary>Describe the HTTP exchange independently of the service command and its domain result.</summary>
internal static class ContractEndpointExtensions
{
    internal static RouteHandlerBuilder WithContract<TRequest, TResponse>(this RouteHandlerBuilder route) =>
        route.WithMetadata(new ContractEndpointMetadata(typeof(TRequest), typeof(TResponse))).Produces<TResponse>();

    internal static RouteHandlerBuilder WithContract<TResponse>(this RouteHandlerBuilder route) =>
        route.WithMetadata(new ContractEndpointMetadata(typeof(void), typeof(TResponse))).Produces<TResponse>();

    internal static RouteHandlerBuilder WithStreamContract<TFrame>(this RouteHandlerBuilder route, string contentType) =>
        route.WithMetadata(new ContractEndpointMetadata(typeof(void), typeof(TFrame))).Produces<TFrame>(contentType: contentType);
}
