namespace Aw.Sindri.Host.Endpoints;

/// <summary>The types carried over HTTP. A request with no body uses <see cref="void"/>.</summary>
/// <param name="Request">The body before binding path, query or caller fields.</param>
/// <param name="Response">The success payload, or one event for a stream.</param>
internal sealed record ContractEndpointMetadata(Type Request, Type Response);
