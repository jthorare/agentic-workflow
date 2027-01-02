namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A column's rule for the proof gate.</summary>
/// <param name="Column">The column.</param>
/// <param name="Workflow">The workflow.</param>
/// <param name="Saved">False when the column had a rule already, which was left as it is.</param>
public sealed record BoardProofRule(string Column, string Workflow, bool Saved);
