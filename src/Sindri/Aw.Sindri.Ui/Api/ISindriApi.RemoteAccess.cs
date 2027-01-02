using Aw.Kernel;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Api;

/// <summary>The remote access calls of the API (<see cref="ISindriApi"/>, continued).</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/remote. An older Sindri answers a bare 404 (OlderSindri.IsNotServed).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Where remote access stands, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<RemoteStatusView>> RemoteStatus(Uri api, CancellationToken cancellationToken);

    /// <summary>POST /sindri/remote/on or /off.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="on">Which one.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Where remote access stands after it, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<RemoteStatusView>> SetRemote(Uri api, bool on, CancellationToken cancellationToken);

    /// <summary>POST /sindri/remote/devices/{id}/revoke: removes a paired device and closes its connections.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="device">The device's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The accepted removal, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<RemoteRevokedView>> RevokeRemoteDevice(Uri api, string device, CancellationToken cancellationToken);
}
