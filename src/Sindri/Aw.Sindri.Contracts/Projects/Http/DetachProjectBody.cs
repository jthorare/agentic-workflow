namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>The body of POST /sindri/projects/{projectId}/detach: '{version}'; the project comes from the route.</summary>
/// <param name="Version">The version the owner saw (required: a missing one is a 400).</param>
public sealed record DetachProjectBody(long Version);
