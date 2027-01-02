using Aw.Sindri.Contracts.Routes;
using System.Net;
using System.Text.Json;

namespace Aw.Sindri.Cli.Mcp;

internal sealed partial class McpGatewayBridge
{
    private async Task Watch(CancellationToken cancellationToken)
    {
        var delay = options.FirstDelay;
        try
        {
            await _initialized.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    delay = await FollowCatalog(delay, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    _refreshOnConnect = true;
                    await log.WriteLineAsync($"gateway: catalog stream failed: {ex.GetType().Name}").ConfigureAwait(false);
                }

                await Task.Delay(delay, options.Clock, cancellationToken).ConfigureAwait(false);
                delay = NextDelay(delay);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // EOF or SIGTERM
        }
    }

    // A restart can reset the revision. Even the first snapshot can hide changes if a list
    // request started before the stream subscribed.
    private bool _refreshOnConnect;

    private async Task<TimeSpan> FollowCatalog(TimeSpan delay, CancellationToken cancellationToken)
    {
        using var response = await OpenStream(cancellationToken).ConfigureAwait(false);
        if (response?.StatusCode == HttpStatusCode.NotFound)
        {
            await Poll(cancellationToken).ConfigureAwait(false);
            return options.PollInterval;
        }

        if (response?.IsSuccessStatusCode == true)
        {
            await foreach (var _ in Changes(response, cancellationToken).ConfigureAwait(false))
            {
                delay = options.FirstDelay;
                if (_refreshOnConnect || _listingStarted)
                {
                    await Notify(cancellationToken).ConfigureAwait(false);
                }

                _refreshOnConnect = true;
            }
        }

        _refreshOnConnect = true;
        return delay;
    }

    private async Task<HttpResponseMessage?> OpenStream(CancellationToken cancellationToken)
    {
        using var timer = new CancellationTokenSource(options.TryTimeout, options.Clock);
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, cancellationToken);
        if (await endpoint(attempt.Token).ConfigureAwait(false) is not { } baseUrl)
        {
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUrl, SindriRoutes.McpCatalogStream));
        request.Headers.Accept.ParseAdd("text/event-stream");
        foreach (var (name, value) in headers)
        {
            _ = request.Headers.TryAddWithoutValidation(name, value);
        }

        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, attempt.Token).ConfigureAwait(false);
    }

    private static async IAsyncEnumerable<long> Changes(HttpResponseMessage response,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false));
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                using var frame = JsonDocument.Parse(line[6..]);
                yield return frame.RootElement.GetProperty("revision").GetInt64();
            }
        }
    }

    private async Task Poll(CancellationToken cancellationToken)
    {
        var (answer, _) = await TryPost("{\"jsonrpc\":\"2.0\",\"id\":\"gw-poll\",\"method\":\"tools/list\"}", options.TryTimeout, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            _refreshOnConnect = true;
            return;
        }

        var polled = ReplyOf(answer, id: null);
        if (polled["result"] is null)
        {
            return;   // an error or a non-frame body says nothing about the catalog: keep the old hash
        }

        var hash = HashOf(polled);
        var changed = _refreshOnConnect || (_catalogHash is not null && !string.Equals(_catalogHash, hash, StringComparison.Ordinal));
        _catalogHash = hash;
        _refreshOnConnect = false;
        if (changed)
        {
            await Notify(cancellationToken).ConfigureAwait(false);
        }
    }

    private Task Notify(CancellationToken cancellationToken) => Write("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/tools/list_changed\"}", cancellationToken);
}
