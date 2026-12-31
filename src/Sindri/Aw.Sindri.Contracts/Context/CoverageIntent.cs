namespace Aw.Sindri.Contracts.Context;

/// <summary>Intent coverage.</summary>
/// <param name="Covered">Covered, as served.</param>
/// <param name="Of">Of, as served.</param>
public sealed record CoverageIntent(
    int Covered,
    int Of);
