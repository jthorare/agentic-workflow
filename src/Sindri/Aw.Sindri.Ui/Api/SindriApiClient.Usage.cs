using Aw.Kernel;

namespace Aw.Sindri.Ui.Api;

/// <summary>The usage limits read (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<UsageLimitsView>> UsageLimits(Uri api, CancellationToken cancellationToken) =>
        Get<UsageLimitsView>(api, "/sindri/usage-limits", cancellationToken, view: false);
}
