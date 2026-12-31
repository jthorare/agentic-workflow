namespace Aw.Workshop.Core.Proxy;

/// <summary>Configuration for starting a workshop loopback reverse proxy and PostHog stand-in.</summary>
/// <param name="UpstreamPort">Loopback port of the upstream workshop web server.</param>
/// <param name="UpstreamHost">Loopback address of the upstream server (defaults to '127.0.0.1').</param>
/// <param name="TrafficCapacity">Maximum entries retained in the traffic ring buffer (defaults to 500).</param>
/// <param name="RequestGate">Optional Chaos Time Strip gate applied before forwarding requests.</param>
/// <param name="ProxyPort">Optional explicit loopback port for the front-door proxy; 0 assigns an ephemeral free port.</param>
/// <param name="PostHogPort">Optional explicit loopback port for the PostHog stand-in; 0 assigns an ephemeral free port.</param>
/// <param name="BindIPv6Loopback">Bind the front door to ::1 instead of 127.0.0.1.</param>
public sealed record WorkshopProxyOptions(
    int UpstreamPort,
    string UpstreamHost = "127.0.0.1",
    int TrafficCapacity = 500,
    IWorkshopRequestGate? RequestGate = null,
    int ProxyPort = 0,
    int PostHogPort = 0,
    bool BindIPv6Loopback = false);
