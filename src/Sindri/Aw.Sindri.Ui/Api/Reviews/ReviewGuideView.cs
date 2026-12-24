namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>An importance-ordered review guide served on <see cref="ReviewPage"/>.</summary>
/// <param name="Source">'jev' or 'heuristic'.</param>
/// <param name="Model">The Jev model id when Source is 'jev'; null otherwise.</param>
/// <param name="Sections">Ordered review sections, highest importance first.</param>
internal sealed record ReviewGuideView(string Source, string? Model, IReadOnlyList<ReviewGuideSectionView> Sections);
