namespace Aw.Sindri.Host.Mcp;

// The catalog watcher of the gateway bridge: polls tools/list and tells the client when the list changed or Sindri came back.
internal sealed partial class McpGatewayBridge
{
    // Once the client has initialized, asks tools/list now and then and tells the client when the list changed or Sindri came back.
    private async Task Watch(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(options.PollInterval, cancellationToken).ConfigureAwait(false);
                if (_initialized)
                {
                    await PollQuietly(cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the bridge ends
        }
    }

    // A write to a client that went away must not end the watcher (and with it Run): the next read ends the bridge.
    private async Task PollQuietly(CancellationToken cancellationToken)
    {
        try
        {
            await Poll(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)   // boundary: one bad poll must not end the watcher, or list_changed stops and Run rethrows at exit
        {
            await log.WriteLineAsync($"gateway: poll failed: {ex.GetType().Name}").ConfigureAwait(false);
        }
    }

    private async Task Poll(CancellationToken cancellationToken)
    {
        var (answer, _) = await TryPost("{\"jsonrpc\":\"2.0\",\"id\":\"gw-poll\",\"method\":\"tools/list\"}", options.TryTimeout, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            _recovered = true;
            return;
        }

        var polled = ReplyOf(answer, id: null);
        if (polled["result"] is null)
        {
            return;   // an error or a non-frame body says nothing about the catalog: keep the old hash
        }

        var hash = HashOf(polled);
        var changed = _recovered || (_catalogHash is not null && !string.Equals(_catalogHash, hash, StringComparison.Ordinal));
        _catalogHash = hash;
        _recovered = false;
        if (changed)
        {
            await Notify(cancellationToken).ConfigureAwait(false);
        }
    }

    private Task Notify(CancellationToken cancellationToken) => Write("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/tools/list_changed\"}", cancellationToken);
}
