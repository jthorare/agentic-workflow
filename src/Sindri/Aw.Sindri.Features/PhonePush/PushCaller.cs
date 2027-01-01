using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.PhonePush;

/// <summary>The two answers both address writes share: who may write one, and what a device that lost its pairing hears.</summary>
internal static class PushCaller
{
    internal static Result<DeviceId> Device(ICallerContextAccessor callers) =>
        callers.Current is { Class: CallerClass.RemoteHuman, RemoteDevice: { } device }
            ? device : SindriErrors.AuthRefused.With("A notification address is for a paired device on the remote port");

    internal static Result<PushAddressResponse> Stored(Result<bool> written, bool notifications) =>
        written.IsError ? written.Error
        : written.Value ? new PushAddressResponse(notifications)
        : SindriErrors.RemoteUnauthorized.With(
            "This device isn't paired, or its pairing was revoked (fix: on the host run 'sindri remote pair', then pair this device again)");
}
