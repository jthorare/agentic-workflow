using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>A paired device and its credential. The credential travels in the body of this answer, once: never in a cookie, a log or the ledger, which keeps its hash.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Name">Its name as stored.</param>
/// <param name="Token">The device's 256-bit credential, shown this once.</param>
internal sealed record PairDeviceResponse(DeviceId DeviceId, string Name, string Token);
