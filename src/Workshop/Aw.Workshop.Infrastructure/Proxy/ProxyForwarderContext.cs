using Aw.Workshop.Core.Proxy;

namespace Aw.Workshop.Infrastructure.Proxy;

internal sealed record ProxyForwarderContext(
    string UpstreamHost,
    int UpstreamPort,
    IWorkshopRequestGate? RequestGate,
    TimeProvider Clock,
    TrafficRingBuffer Traffic,
    SocketTracker Sockets);
