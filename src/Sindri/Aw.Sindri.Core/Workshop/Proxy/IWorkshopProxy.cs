namespace Aw.Sindri.Core.Workshop.Proxy;

/// <summary>Port: starts a loopback authenticated reverse-proxy front door and PostHog stand-in for a workshop web server.</summary>
public interface IWorkshopProxy
{
    /// <summary>Starts the loopback reverse proxy and PostHog stand-in targeting the configured upstream server.</summary>
    /// <param name="options">Upstream target, ring-buffer capacity, optional chaos request gate, and optional fixed ports.</param>
    /// <param name="cancellationToken">Cancels startup.</param>
    /// <returns>A live handle that exposes URLs, token, snapshots, and clean async shutdown.</returns>
    public ValueTask<WorkshopProxyHandle> Start(WorkshopProxyOptions options, CancellationToken cancellationToken);
}
