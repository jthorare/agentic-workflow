using Aw.Kernel;
using Aw.Sindri.Ui.Api.Search;

namespace Aw.Sindri.Ui.Api;

/// <summary>The palette's search (<see cref="ISindriApi"/>, continued; issue 6088).</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/search?q=: the pull requests and issues Sindri already keeps.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="query">What was typed.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What was found, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<SearchAnswer>> Search(Uri api, string query, CancellationToken cancellationToken);
}
