namespace Aw.Sindri.Core.Missions;

/// <summary>One stage as the file names it, before it is checked.</summary>
/// <param name="Stage">The stage's name in the file.</param>
/// <param name="Needs">The names it needs.</param>
/// <param name="ObjectiveProof">The deterministic proof criteria declared on the stage.</param>
public sealed record ReadStage(string Stage, IReadOnlyList<string> Needs, IReadOnlyList<string> ObjectiveProof);
