using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Aw.Sindri.Core.Mcp;

/// <summary>One revision sequence per running Sindri. A slow gateway only needs the newest revision to refresh its list.</summary>
public sealed class McpCatalogChanges
{
    private readonly Lock _gate = new();
    private readonly HashSet<ChannelWriter<(long Revision, string Reason)>> _listeners = [];
    private long _revision;

    /// <summary>True while at least one gateway is listening.</summary>
    public bool HasListeners { get { lock (_gate) { return _listeners.Count != 0; } } }

    /// <summary>Advance the catalog after the changed tools are visible to a new listing.</summary>
    /// <param name="reason">The transition, without any tool or repo data.</param>
    public void Publish(string reason)
    {
        lock (_gate)
        {
            _revision++;
            foreach (var listener in _listeners)
            {
                _ = listener.TryWrite((_revision, reason));
            }
        }
    }

    /// <summary>Send a snapshot first, then transitions in publication order.</summary>
    /// <param name="cancellationToken">Disconnects the subscriber.</param>
    /// <returns>The revision and reason for each refresh.</returns>
    public async IAsyncEnumerable<(long Revision, string Reason)> Subscribe([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var queue = Channel.CreateBounded<(long, string)>(new BoundedChannelOptions(64) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });
        lock (_gate)
        {
            _ = queue.Writer.TryWrite((_revision, "boot"));
            _ = _listeners.Add(queue.Writer);
        }

        try
        {
            await foreach (var change in queue.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return change;
            }
        }
        finally
        {
            lock (_gate)
            {
                _ = _listeners.Remove(queue.Writer);
            }
        }
    }
}
