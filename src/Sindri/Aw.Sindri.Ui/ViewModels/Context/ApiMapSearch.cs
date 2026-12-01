using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The ranked search over GET /sindri/context/search: what the box typed means as words, best match first.</summary>
internal sealed class ApiMapSearch : IMapSearch
{
    private const int Limit = 200;   // the route's most

    private readonly ContextPorts _ports;
    private readonly Func<string?> _repo;

    /// <summary>Makes the search over the API.</summary>
    /// <param name="ports">The API and its address.</param>
    /// <param name="repo">The repo the page reads now, or null.</param>
    internal ApiMapSearch(ContextPorts ports, Func<string?> repo)
    {
        _ports = ports;
        _repo = repo;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MapSearchHit>> Search(string query, CancellationToken cancellationToken)
    {
        if (_ports.ApiUrl() is not { } api || string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var read = await _ports.Api.ContextSearch(api, new ContextSearchQuery(query.Trim(), Limit, _repo()), cancellationToken).ConfigureAwait(true);
        return read.IsError ? [] : [.. read.Value.Hits.Select(h => new MapSearchHit(h.Key, h.Kind, h.Label, h.Area, h.Repo, h.Score, h.Matched, h.Snippet))];
    }
}
