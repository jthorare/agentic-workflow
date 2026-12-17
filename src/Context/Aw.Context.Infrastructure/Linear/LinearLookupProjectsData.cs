namespace Aw.Context.Infrastructure.Linear;

/// <summary>The data of the LookupProjects operation.</summary>
/// <param name="Projects">The Projects Linear serves.</param>
internal sealed record LinearLookupProjectsData(LinearConnection<LinearLookupsProject> Projects);
