using System.Text.Json;
using Aw.Sindri.Features.Search;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary><see cref="ISearchFencing"/> with the search plan of <see cref="FencePlan"/>.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class SearchFencing(JsonSerializerOptions json) : ISearchFencing
{
    public IResult Found(SearchResponse found) => McpFencing.JsonResult(found, json, FencePlan.Search);
}
