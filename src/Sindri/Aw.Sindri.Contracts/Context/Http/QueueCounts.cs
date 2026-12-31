namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Undecided entries per group.</summary>
/// <param name="Deterministic">Deterministic proposals.</param>
/// <param name="Model">Model proposals and suggested links.</param>
/// <param name="Orphaned">Orphaned overrides.</param>
public sealed record QueueCounts(int Deterministic, int Model, int Orphaned);
