using Aw.Kernel;
using Aw.Kernel.Json;

namespace Aw.Sindri.Ui.Api;

/// <summary>The banner switch's calls (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    private const string NotificationsRoute = "/sindri/notifications";

    /// <inheritdoc />
    public Task<Result<BannersView>> Banners(Uri api, CancellationToken cancellationToken) =>
        Get<BannersView>(api, NotificationsRoute, cancellationToken);

    /// <inheritdoc />
    public Task<Result<BannersView>> SetBanners(Uri api, bool on, CancellationToken cancellationToken) =>
        Call<BannersView>(api, HttpMethod.Post, NotificationsRoute, cancellationToken, new CallOptions(Content: AwJson.Serialize(new BannersView(on), Json)));
}
