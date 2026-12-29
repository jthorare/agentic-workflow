using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Search;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/search?q= (issue 6088; query): the pull requests and issues the palette lists. A session caller's titles are inside the untrusted fence.</summary>
internal static class SearchEndpoint
{
    internal static RouteGroupBuilder MapSearch(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/search", static async Task<IResult> (string? q, IService<SearchRequest, SearchResponse> service, ICallerContextAccessor callers, ISearchFencing fencing, CancellationToken ct) =>
        {
            var found = await service.Handle(new SearchRequest(q), ct).ConfigureAwait(false);
            return found.IsError || callers.Current?.Class != CallerClass.Session ? found.ToHttpResult() : fencing.Found(found.Value);
        });
        return group;
    }
}
