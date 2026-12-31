namespace Aw.Sindri.Contracts.Connections.Http;

/// <summary>The connections, sorted by name.</summary>
/// <param name="Connections">The views.</param>
public sealed record ListConnectionsResponse(IReadOnlyList<ConnectionView> Connections);
