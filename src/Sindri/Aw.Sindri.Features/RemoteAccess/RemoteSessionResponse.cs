using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>The calling device.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Name">Its name.</param>
internal sealed record RemoteSessionResponse(DeviceId DeviceId, string Name);
