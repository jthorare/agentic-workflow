using Aw.Kernel;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Api;

/// <summary>The remote access calls (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<RemoteStatusView>> RemoteStatus(Uri api, CancellationToken cancellationToken) =>
        Get<RemoteStatusView>(api, RemoteRoutes.Status, cancellationToken);

    /// <inheritdoc />
    public Task<Result<RemoteStatusView>> SetRemote(Uri api, bool on, CancellationToken cancellationToken) =>
        Call<RemoteStatusView>(api, HttpMethod.Post, on ? RemoteRoutes.On : RemoteRoutes.Off, cancellationToken, new CallOptions());

    /// <inheritdoc />
    public Task<Result<RemoteRevokedView>> RevokeRemoteDevice(Uri api, string device, CancellationToken cancellationToken) =>
        Call<RemoteRevokedView>(api, HttpMethod.Post, RemoteRoutes.Revoke(device), cancellationToken, new CallOptions());
}
