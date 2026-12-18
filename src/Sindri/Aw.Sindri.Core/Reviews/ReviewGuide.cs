namespace Aw.Sindri.Core.Reviews;

/// <summary>An importance-ordered breakdown of a pull request (guided review, triaged by Jev or deterministic heuristics).</summary>
/// <param name="Source">'jev' when scored by Jev, or 'heuristic' when built from deterministic path and diff rules.</param>
/// <param name="Model">The Jev model id (for example 'jev-1.16.0') when <paramref name="Source"/> is 'jev'; null otherwise.</param>
/// <param name="Sections">Ordered review sections, highest importance first.</param>
/// <param name="Files">Per-file triage scores and risk flags.</param>
public sealed record ReviewGuide(
    string Source,
    string? Model,
    IReadOnlyList<ReviewGuideSection> Sections,
    IReadOnlyList<ReviewGuideFile> Files);
