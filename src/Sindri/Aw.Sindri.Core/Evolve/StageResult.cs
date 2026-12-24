namespace Aw.Sindri.Core.Evolve;

/// <summary>What a conditional stage write did.</summary>
/// <param name="Applied">True when the write landed; false when the row changed after the gate read it (a hold or a reject won), so nothing was written.</param>
/// <param name="Current">The row now: the staged or held one when applied, the row as it stands when lost.</param>
public sealed record StageResult(bool Applied, StoredProposal Current);
