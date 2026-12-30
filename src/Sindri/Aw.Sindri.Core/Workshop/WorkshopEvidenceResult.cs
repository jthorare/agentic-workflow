namespace Aw.Sindri.Core.Workshop;

/// <summary>Response payload returned by 'workshop_evidence'.</summary>
/// <param name="BoardKey">Scoped board key.</param>
/// <param name="RepoKey">Scoped repo key.</param>
/// <param name="Items">Scrubbed evidence items matching the query.</param>
public sealed record WorkshopEvidenceResult(
    string BoardKey,
    string RepoKey,
    IReadOnlyList<WorkshopEvidenceItem> Items);
