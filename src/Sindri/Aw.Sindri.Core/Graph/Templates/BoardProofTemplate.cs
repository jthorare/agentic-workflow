namespace Aw.Sindri.Core.Graph.Templates;

/// <summary>One workflow of a proven board, made for one repo.</summary>
/// <param name="Stage">What it is for, as the start of its slug ('proof-gate').</param>
/// <param name="TurnsOn">Whether 'sindri board enable-proof-gate' turns it on. The two that start agents stay off until the owner turns them on.</param>
/// <param name="Spec">The workflow.</param>
public sealed record BoardProofTemplate(string Stage, bool TurnsOn, GraphSpec Spec);
