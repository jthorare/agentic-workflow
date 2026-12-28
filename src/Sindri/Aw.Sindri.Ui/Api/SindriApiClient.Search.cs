using Aw.Kernel;
using Aw.Sindri.Ui.Api.Search;

namespace Aw.Sindri.Ui.Api;

/// <summary>The palette's search (<see cref="SindriApiClient"/>, continued; issue 6088).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<SearchAnswer>> Search(Uri api, string query, CancellationToken cancellationToken) =>
        Get<SearchAnswer>(api, "/sindri/search?q=" + Uri.EscapeDataString(query), cancellationToken);
}
