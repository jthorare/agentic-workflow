namespace Aw.Sindri.Core.Tunnel;

/// <summary>Whoever watches a keeper: the terminal it runs in, or the app that started it.</summary>
public interface ITunnelWatcher
{
    /// <summary>Tells the watcher about one change.</summary>
    /// <param name="status">The change.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that ends when it is told.</returns>
    public ValueTask Tell(TunnelStatus status, CancellationToken cancellationToken);
}
