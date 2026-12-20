namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>The host's 'GET /app/ready'.</summary>
/// <param name="Service">"sindri-remote".</param>
/// <param name="InstallId">The id of that Sindri home.</param>
internal sealed record ReadyWire(string Service, string InstallId);
