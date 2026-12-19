using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The answer of POST /app/pair.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Name">Its name as stored.</param>
/// <param name="Token">The credential, only for transport "bearer"; a page's travels in the cookie.</param>
internal sealed record RemotePaired(DeviceId DeviceId, string Name, string? Token);
