namespace Aw.Sindri.Core.Workshop;

/// <summary>Response payload returned by 'workshop_compare'.</summary>
/// <param name="BoardKey">Scoped board key.</param>
/// <param name="RepoKey">Scoped repo key.</param>
/// <param name="RunKey">Multiverse run key.</param>
/// <param name="DiffCount">Number of observed branch divergences.</param>
/// <param name="Branches">Scrubbed observation branches.</param>
public sealed record WorkshopCompareSnapshot(
    string BoardKey,
    string RepoKey,
    string RunKey,
    int DiffCount,
    IReadOnlyList<WorkshopCompareBranch> Branches);
