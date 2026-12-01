using Aw.Kernel;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The ranked search route of the fake: the API's own golden by default; a test serves its own hits.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<ContextSearchQuery> _searchAsked = [];

    /// <summary>GET /sindri/context/search's answer per query (the get-tab-manager golden by default).</summary>
    public Func<ContextSearchQuery, RouteAnswer> ContextSearchAnswer { get; set; } = _ => RouteAnswer.Api("context-search", "get-tab-manager");

    /// <summary>The searches asked, in order.</summary>
    public IReadOnlyList<ContextSearchQuery> ContextSearchAsked { get { lock (_gate) { return [.. _searchAsked]; } } }

    public Task<Result<MapSearchView>> ContextSearch(Uri api, ContextSearchQuery query, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _searchAsked.Add(query);
        }

        return Task.FromResult(NotReceived<MapSearchView>(api) ?? Answer<MapSearchView>(api, "/sindri/context/search", ContextSearchAnswer(query)));
    }
}
