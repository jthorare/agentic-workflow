using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api;

/// <summary>The usage limits read (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<UsageLimitsView>> UsageLimits(Uri api, CancellationToken cancellationToken) =>
        Get<UsageLimitsView>(api, SindriRoutes.UsageLimits, cancellationToken, view: false);
}
