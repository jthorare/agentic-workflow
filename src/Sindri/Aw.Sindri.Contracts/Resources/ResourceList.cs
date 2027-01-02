namespace Aw.Sindri.Contracts.Resources;

/// <summary>GET /sindri/resources.</summary>
/// <param name="Resources">The resources.</param>
public sealed record ResourceList(IReadOnlyList<ResourceView> Resources);
