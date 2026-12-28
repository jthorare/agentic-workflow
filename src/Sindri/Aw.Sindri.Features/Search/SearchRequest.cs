using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Search;

/// <summary>'GET /sindri/search?q=' (issue 6088; query): the pull requests and issues Sindri already keeps that the words, number, key or pasted link point at.</summary>
/// <param name="Q">What was typed.</param>
internal sealed record SearchRequest(string? Q) : IQuery<SearchResponse>;
