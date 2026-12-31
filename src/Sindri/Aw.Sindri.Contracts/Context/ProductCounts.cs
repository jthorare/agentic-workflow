namespace Aw.Sindri.Contracts.Context;

/// <summary>The product band's counts.</summary>
/// <param name="Own">Own, as served.</param>
/// <param name="Affects">Affects, as served.</param>
public sealed record ProductCounts(
    int Own,
    int Affects);
