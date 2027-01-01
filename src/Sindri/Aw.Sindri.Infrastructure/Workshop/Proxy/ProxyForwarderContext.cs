using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed record ProxyForwarderContext(
    string UpstreamHost,
    int UpstreamPort,
    IWorkshopRequestGate? RequestGate,
    TimeProvider Clock,
    TrafficRingBuffer Traffic,
    SocketTracker Sockets);
