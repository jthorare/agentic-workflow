using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api;

/// <summary>The banner switch's calls (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    private const string NotificationsRoute = SindriRoutes.Notifications;

    /// <inheritdoc />
    public Task<Result<BannersView>> Banners(Uri api, CancellationToken cancellationToken) =>
        Get<BannersView>(api, NotificationsRoute, cancellationToken);

    /// <inheritdoc />
    public Task<Result<BannersView>> SetBanners(Uri api, bool on, CancellationToken cancellationToken) =>
        Call<BannersView>(api, HttpMethod.Post, NotificationsRoute, cancellationToken, new CallOptions(Content: Payload.From(new BannersView(on), Json)));
}
