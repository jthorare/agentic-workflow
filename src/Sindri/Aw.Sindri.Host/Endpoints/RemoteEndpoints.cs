using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.RemoteAccess;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The owner's remote access routes on Sindri's own port (boards PR 13): GET /sindri/remote reads where it stands; POST /sindri/remote/on and /off open and
/// close the remote port; POST /sindri/remote/pair-codes mints a pair code; POST /sindri/remote/devices/{id}/revoke revokes a device. Off and revoke are
/// open to every agent session; the read, on and a pair code need this start's token, so a sandboxed session gets SND-AUTH-002. A paired device never reaches
/// /sindri/remote at all.
/// </summary>
internal static class RemoteEndpoints
{
    internal static RouteGroupBuilder MapRemoteReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/remote", static async (IService<GetRemoteStatusRequest, RemoteStatusResponse> service, CancellationToken ct) =>
            (await service.Handle(new GetRemoteStatusRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.RemoteStatusView>();
        return group;
    }

    internal static RouteGroupBuilder MapRemoteWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/remote/on", static async (IService<TurnRemoteOnRequest, RemoteStatusResponse> service, CancellationToken ct) =>
            (await service.Handle(new TurnRemoteOnRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.RemoteStatusView>();
        _ = group.MapPost("/remote/off", static async (IService<TurnRemoteOffRequest, RemoteStatusResponse> service, CancellationToken ct) =>
            (await service.Handle(new TurnRemoteOffRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Sessions.Http.RemoteStatusResponse>();
        _ = group.MapPost("/remote/pair-codes", static async (IService<MintPairCodeRequest, MintPairCodeResponse> service, CancellationToken ct) =>
            (await service.Handle(new MintPairCodeRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Sessions.Http.MintPairCodeResponse>();
        _ = group.MapPost("/remote/devices/{id}/revoke", static async (string id, IService<RevokeDeviceRequest, RevokeDeviceResponse> service, CancellationToken ct) =>
            DeviceId.TryFrom(id, out var device)
                ? (await service.Handle(new RevokeDeviceRequest(device), ct).ConfigureAwait(false)).ToHttpResult()
                : ((Result<RevokeDeviceResponse>)SindriErrors.InvalidInput.With("'" + SafeText.Line(SafeText.Escape(id),
                    80) + "' isn't a device id (dev_…)")).ToHttpResult())
            .WithContract<Contracts.RemoteRevokedView>();
        return group;
    }
}
