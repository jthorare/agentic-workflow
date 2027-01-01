namespace Aw.Sindri.Core.Workshop;

/// <summary>Scrubbed World Graph map response returned by 'workshop_map'.</summary>
/// <param name="BoardKey">Board key scoped to this snapshot.</param>
/// <param name="RepoKey">Repository key scoped to this snapshot.</param>
/// <param name="FactsCount">Number of scrubbed facts visible in scope.</param>
/// <param name="EdgesCount">Number of scrubbed edges visible in scope.</param>
/// <param name="Routes">Filtered route entries (for example 'POST /api/orders').</param>
/// <param name="Snapshots">Filtered commit snapshot names.</param>
public sealed record WorkshopMapSnapshot(
    string BoardKey,
    string RepoKey,
    int FactsCount,
    int EdgesCount,
    IReadOnlyList<string> Routes,
    IReadOnlyList<string> Snapshots);
