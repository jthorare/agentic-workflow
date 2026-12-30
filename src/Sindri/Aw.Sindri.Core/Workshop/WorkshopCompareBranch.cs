namespace Aw.Sindri.Core.Workshop;

/// <summary>One Multiverse branch observation entry returned by 'workshop_compare'.</summary>
/// <param name="World">World label (for example 'base' or 'head').</param>
/// <param name="Branch">Observation branch name (for example 'multiverse/run-1/base').</param>
/// <param name="Summary">Scrubbed branch summary.</param>
public sealed record WorkshopCompareBranch(string World, string Branch, string Summary);
