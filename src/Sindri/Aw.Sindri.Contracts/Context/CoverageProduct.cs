namespace Aw.Sindri.Contracts.Context;

/// <summary>Product coverage.</summary>
/// <param name="Confirmed">Confirmed, as served.</param>
/// <param name="Of">Of, as served.</param>
public sealed record CoverageProduct(
    int Confirmed,
    int Of);
