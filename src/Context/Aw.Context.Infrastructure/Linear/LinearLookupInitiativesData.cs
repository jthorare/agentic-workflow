namespace Aw.Context.Infrastructure.Linear;

/// <summary>The data of the LookupInitiatives operation.</summary>
/// <param name="Initiatives">The Initiatives Linear serves.</param>
internal sealed record LinearLookupInitiativesData(LinearConnection<LinearLookupsInitiative> Initiatives);
