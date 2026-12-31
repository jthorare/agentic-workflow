using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>One source's reference under a citation.</summary>
/// <param name="Source">The source.</param>
/// <param name="Id">The record's id in it.</param>
/// <param name="Version">The cited version.</param>
public sealed record CitationRef(SourceId Source, ExternalId Id, SourceVersion Version)
{
    public SourceVersion? Current { get; init; }
    public DateTimeOffset? FetchedAt { get; init; }
}
