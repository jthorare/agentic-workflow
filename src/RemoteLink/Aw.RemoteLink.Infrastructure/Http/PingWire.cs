namespace Aw.RemoteLink.Infrastructure.Http;

/// <summary>The answer of 'GET /sindri/ping'.</summary>
/// <param name="Pid">The Sindri's process id.</param>
/// <param name="Epoch">Its start epoch.</param>
internal sealed record PingWire(long Pid = 0, long Epoch = 0);
