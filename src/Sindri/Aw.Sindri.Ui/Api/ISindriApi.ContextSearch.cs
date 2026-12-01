using Aw.Kernel;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.Api;

/// <summary>The app's reads of the API (<see cref="ISindriApi"/>, continued): the ranked search over the context map.</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/context/search: ranked full-text matches over the map (labels, paths, record titles, quotes), best first.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="query">The words, the limit and the repo.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The matches, the API's refusal (SND-CONTEXT-006 for no words), or SND-UI-002/003.</returns>
    public Task<Result<MapSearchView>> ContextSearch(Uri api, ContextSearchQuery query, CancellationToken cancellationToken);
}
