using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Host.Commands.Remote;

/// <summary>The keeper's watcher in the container. 'sindri remote connect' points it at its own output before it calls the service; until then changes go nowhere.</summary>
internal sealed class TunnelWatcherSwitch : ITunnelWatcher
{
    /// <summary>Gets or sets where the changes go.</summary>
    internal Func<TunnelStatus, Task>? To { get; set; }

    /// <inheritdoc />
    public async ValueTask Tell(TunnelStatus status, CancellationToken cancellationToken)
    {
        if (To is { } to)
        {
            await to(status).ConfigureAwait(false);
        }
    }
}
