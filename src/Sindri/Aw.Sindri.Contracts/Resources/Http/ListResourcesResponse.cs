namespace Aw.Sindri.Contracts.Resources.Http;

/// <summary>The resources, by owner, kind and name.</summary>
/// <param name="Resources">One row per resource; none when nothing was provisioned.</param>
public sealed record ListResourcesResponse(IReadOnlyList<ResourceView> Resources);
