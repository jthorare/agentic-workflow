namespace Aw.Sindri.Core.Reviews;

/// <summary>Per-file importance classification produced for a pull request.</summary>
/// <param name="Path">Changed file path.</param>
/// <param name="Priority">Assigned section key ('mustReview', 'skim', 'tests' or 'low').</param>
/// <param name="Score">Numeric importance score (0 to 3).</param>
/// <param name="Role">File role ('logic', 'data', 'contract', 'ui', 'tests', 'config' or 'mechanical').</param>
/// <param name="Risks">Risk flags attached to this file.</param>
public sealed record ReviewGuideFile(
    string Path,
    string Priority,
    double Score,
    string Role,
    IReadOnlyList<string> Risks);
