using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>One source's reference under a citation.</summary>
/// <param name="Source">The source.</param>
/// <param name="Id">The record's id in it.</param>
/// <param name="Version">The cited version.</param>
public sealed record CitationRef(SourceId Source, ExternalId Id, SourceVersion Version)
{
    /// <summary>The source's current version when the citation is stale, else null.</summary>
    public SourceVersion? Current { get; init; }
    /// <summary>When the record was fetched. Map-authored: the version's created. Live source hits: when this answer fetched them (the answer's asOf). A synced record: the intent store's 'fetched_at'.</summary>
    public DateTimeOffset? FetchedAt { get; init; }
}
