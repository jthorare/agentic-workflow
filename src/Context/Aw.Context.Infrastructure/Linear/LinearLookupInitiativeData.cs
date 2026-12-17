namespace Aw.Context.Infrastructure.Linear;

/// <summary>The data of the InitiativeProjects operation: one initiative with the next page of its projects.</summary>
/// <param name="Initiative">The Initiative Linear serves.</param>
internal sealed record LinearLookupInitiativeData(LinearLookupsInitiative Initiative);
