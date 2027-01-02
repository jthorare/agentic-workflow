using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api;

/// <summary>The profile route (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<ProfileRead>> ProfileSummary(Uri api, CancellationToken cancellationToken) =>
        Get<ProfileRead>(api, SindriRoutes.Profile, cancellationToken);
}
