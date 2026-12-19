using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>A paired device and its credential. The endpoint decides how the credential travels (a cookie for a browser, the body for a native client); it is never logged or stored.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Name">Its name as stored.</param>
/// <param name="CookieName">The device cookie's name on this install (<see cref="RemoteRequestRules.CookieNameFor"/>).</param>
/// <param name="Token">The device's 256-bit credential, shown this once.</param>
internal sealed record PairDeviceResponse(DeviceId DeviceId, string Name, string Token, string CookieName);
