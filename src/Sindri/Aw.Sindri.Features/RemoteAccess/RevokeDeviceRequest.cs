using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>The owner revokes a paired device (POST /sindri/remote/devices/{id}/revoke, 'sindri remote revoke'): it can no longer connect and its open connections end now.</summary>
/// <param name="Id">The device.</param>
internal sealed record RevokeDeviceRequest(DeviceId Id) : ICommand<RevokeDeviceResponse>;
