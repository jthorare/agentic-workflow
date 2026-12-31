namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One importance section in <see cref="ReviewGuideView"/>.</summary>
/// <param name="Key">Section key ('mustReview', 'skim', 'tests' or 'low').</param>
/// <param name="Title">Section display title.</param>
/// <param name="Priority">Priority tier ('mustReview', 'skim' or 'low').</param>
/// <param name="Summary">Short deterministic summary (files, +/-, risks).</param>
/// <param name="Folded">True when folded by default.</param>
/// <param name="Paths">File paths in this section.</param>
/// <param name="Risks">Distinct risk flags.</param>
public sealed record ReviewGuideSectionView(
    string Key,
    string Title,
    string Priority,
    string Summary,
    bool Folded,
    IReadOnlyList<string> Paths,
    IReadOnlyList<string> Risks)
{
    /// <inheritdoc />
    public override string ToString() => "ReviewGuideSectionView(hidden)";
}
