namespace Aw.Context.Infrastructure.Linear;

/// <summary>The data of the ProjectTeams operation: one project with the next page of its teams.</summary>
/// <param name="Project">The Project Linear serves.</param>
internal sealed record LinearLookupProjectData(LinearLookupsProject Project);
