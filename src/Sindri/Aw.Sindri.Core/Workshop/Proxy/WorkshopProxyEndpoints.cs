namespace Aw.Sindri.Core.Workshop.Proxy;

/// <summary>Bound loopback ports and per-run token for a running workshop proxy.</summary>
/// <param name="ProxyPort">Loopback port of the authenticated front-door reverse proxy.</param>
/// <param name="PostHogPort">Loopback port of the local PostHog stand-in.</param>
/// <param name="Token">Per-run cryptographic hex authentication token.</param>
public sealed record WorkshopProxyEndpoints(int ProxyPort, int PostHogPort, string Token);
