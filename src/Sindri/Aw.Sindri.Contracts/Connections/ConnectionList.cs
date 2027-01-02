namespace Aw.Sindri.Contracts.Connections;

/// <summary>GET /sindri/connections.</summary>
/// <param name="Connections">The connections.</param>
public sealed record ConnectionList(IReadOnlyList<ConnectionView> Connections);
