namespace Aw.Sindri.Core.Reviews;

/// <summary>One importance section in the review guide (e.g., Must review, Worth a look, Tests, Low priority).</summary>
/// <param name="Key">Stable section key: 'mustReview', 'skim', 'tests' or 'low'.</param>
/// <param name="Title">Display title shown on the guide card and diff group header.</param>
/// <param name="Priority">Priority tier: 'mustReview', 'skim' or 'low'.</param>
/// <param name="Summary">Short deterministic summary (file count, +/- lines, risk flags).</param>
/// <param name="Folded">True when the section starts folded in the diff.</param>
/// <param name="Paths">Changed file paths in this section, highest priority first.</param>
/// <param name="Risks">Distinct risk flags surfaced across files in this section.</param>
public sealed record ReviewGuideSection(
    string Key,
    string Title,
    string Priority,
    string Summary,
    bool Folded,
    IReadOnlyList<string> Paths,
    IReadOnlyList<string> Risks);
