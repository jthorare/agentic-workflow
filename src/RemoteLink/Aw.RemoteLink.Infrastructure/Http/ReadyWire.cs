namespace Aw.RemoteLink.Infrastructure.Http;

/// <summary>The answer of 'GET /app/ready'.</summary>
/// <param name="Service">What answers: 'sindri-remote'.</param>
/// <param name="InstallId">The install id text.</param>
internal sealed record ReadyWire(string? Service = null, string? InstallId = null);
