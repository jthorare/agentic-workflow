namespace Aw.Sindri.Contracts.Context;

/// <summary>Whether a band came back empty.</summary>
/// <param name="Empty">Empty, as served.</param>
public sealed record SearchedBand(
    bool Empty);
