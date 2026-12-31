namespace Aw.Sindri.Contracts.Context;

/// <summary>Intent counts of a file map entry.</summary>
/// <param name="Records">Records, as served.</param>
/// <param name="Decisions">Decisions, as served.</param>
public sealed record FileIntent(
    int Records,
    int Decisions);
