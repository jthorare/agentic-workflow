using Aw.Kernel;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Api;

/// <summary>How much of each provider is left.</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/usage-limits.</summary>
    /// <param name="api">The control plane.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The figures, or the error.</returns>
    public Task<Result<UsageLimitsView>> UsageLimits(Uri api, CancellationToken cancellationToken);
}
