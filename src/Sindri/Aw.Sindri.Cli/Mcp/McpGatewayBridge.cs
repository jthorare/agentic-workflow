using Aw.Sindri.Contracts.Routes;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Sindri.Core;

namespace Aw.Sindri.Cli.Mcp;

/// <summary>
/// 'sindri gateway stdio' (Executor MCP layer, PR 3): a stdio MCP server that forwards every JSON-RPC message to Sindri's stateless /sindri/mcp over HTTP. Because Sindri's endpoint holds no session, the bridge
/// survives a Sindri restart: it finds the port again on each try, retries with bounded exponential backoff, and answers SND-GW-002 (-32001) when Sindri stays away past the call deadline, so a tool call never hangs.
/// It tells the client 'notifications/tools/list_changed' when Sindri comes back, and when the tool list changes (a toolkit started, stopped, paused or resumed, or 'mcp.surface' edited). stdout carries
/// JSON-RPC frames only; every diagnostic goes to the caller's log writer.
/// </summary>
/// <param name="endpoint">The base URL of the running control plane, read fresh on every try; null when none runs.</param>
/// <param name="handler">The HTTP handler the bridge's client uses.</param>
/// <param name="options">The backoff and deadline.</param>
/// <param name="headers">The headers every request carries (X-Sindri-Repo, X-Sindri-Catalog).</param>
/// <param name="log">Where diagnostics go (stderr).</param>
internal sealed partial class McpGatewayBridge(Func<CancellationToken, ValueTask<Uri?>> endpoint, HttpMessageHandler handler, McpGatewayOptions options, IReadOnlyDictionary<string, string> headers, TextWriter log) : IDisposable
{
    private const int Unreachable = -32001;
    private const int ParseError = -32700;
    private const int MaxInFlight = 32;
    private const string BusyMessage = "the gateway is busy, retry when a call finishes";

    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly SemaphoreSlim _slots = new(MaxInFlight, MaxInFlight);
    private readonly HttpClient _http = new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    private TextWriter? _out;
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _listingStarted;
    private volatile bool _recovered;
    private string? _catalogHash;

    /// <summary>Releases the HTTP client and the write gate (the handler stays the caller's).</summary>
    public void Dispose()
    {
        _http.Dispose();
        _write.Dispose();
        _slots.Dispose();
    }

    /// <summary>Reads messages from <paramref name="input"/> until it ends, answering each on <paramref name="output"/>.</summary>
    /// <param name="input">The client's stdout: one JSON-RPC message per line.</param>
    /// <param name="output">The client's stdin: one JSON-RPC message per line.</param>
    /// <param name="cancellationToken">Ends the bridge (SIGTERM).</param>
    /// <returns>0 once input ended and outstanding work was cancelled.</returns>
    public async Task<int> Run(TextReader input, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        _out = output;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var watcher = Watch(stop.Token);
        List<Task> pending = [];
        try
        {
            while (await input.ReadLineAsync(cancellationToken).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                if (line.Length > 0)
                {
                    // Keep reading for EOF even if every upstream request is stalled.
                    if (await _slots.WaitAsync(0, cancellationToken).ConfigureAwait(false))
                    {
                        pending.Add(Handle(line, stop.Token));
                    }
                    else
                    {
                        await Handle(line, stop.Token, busy: true).ConfigureAwait(false);
                    }
                }

                _ = pending.RemoveAll(static t => t.IsCompleted);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // SIGTERM: stop reading, finish below
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await Join(pending.Append(watcher)).ConfigureAwait(false);
        }

        return 0;
    }

    private static async Task Join(IEnumerable<Task> tasks)
    {
        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // EOF and signals stop both the stream and outstanding POSTs.
        }
    }

    private async Task Handle(string line, CancellationToken cancellationToken, bool busy = false)
    {
        try
        {
            await Dispatch(line, busy, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await log.WriteLineAsync($"gateway: request failed: {ex.GetType().Name}").ConfigureAwait(false);
            await AnswerFailure(line, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (!busy)
            {
                _ = _slots.Release();
            }
        }
    }

    // A request with an id always gets an answer: a harness waits on it with no timeout of its own.
    private async Task AnswerFailure(string line, CancellationToken cancellationToken)
    {
        try
        {
            if (JsonNode.Parse(line, documentOptions: _inputOptions) is JsonObject { } frame && frame["id"] is { } id && frame["method"] is not null)
            {
                await Write(ErrorFrame(id.DeepClone(), -32603, "the bridge failed on this request (its stderr names the cause)").ToJsonString(), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or ObjectDisposedException)
        {
            await log.WriteLineAsync($"gateway: no answer written: {ex.GetType().Name}").ConfigureAwait(false);
        }
    }

    private async Task Dispatch(string line, bool busy, CancellationToken cancellationToken)
    {
        JsonNode? message;
        try
        {
            message = JsonNode.Parse(line, documentOptions: _inputOptions);
        }
        catch (System.Text.Json.JsonException)
        {
            await Write(ErrorFrame(id: null, ParseError, $"{SindriErrors.GatewayBadFrame.Code}: the line is not JSON").ToJsonString(), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (message is not JsonObject frame || !frame.TryGetPropertyValue("method", out var value))
        {
            return;   // a client's reply to a server request: the stateless endpoint sends none
        }

        if (value is not JsonValue method || !method.TryGetValue<string>(out var name))
        {
            await Write(ErrorFrame(frame["id"]?.DeepClone(), -32600, $"{SindriErrors.GatewayBadFrame.Code}: method is not a string").ToJsonString(), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (busy)
        {
            if (frame["id"] is { } id)
            {
                await Write(ErrorFrame(id.DeepClone(), -32000, BusyMessage).ToJsonString(), cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        if (frame["id"] is null)
        {
            _ = await Post(line, once: false, cancellationToken).ConfigureAwait(false);   // a notification: forwarded, no answer expected
            return;
        }

        await Answer(frame, name, line, cancellationToken).ConfigureAwait(false);
    }

    private async Task Answer(JsonObject frame, string method, string line, CancellationToken cancellationToken)
    {
        var listing = string.Equals(method, "tools/list", StringComparison.Ordinal);
        if (listing)
        {
            _listingStarted = true;
        }

        var toolCall = string.Equals(method, "tools/call", StringComparison.Ordinal);
        var posted = await Post(toolCall ? BoundWait(frame, line) : line, once: toolCall, cancellationToken).ConfigureAwait(false);
        var id = frame["id"]?.DeepClone();
        if (posted is null)
        {
            await Write(ErrorFrame(id, Unreachable, string.Create(CultureInfo.InvariantCulture, $"{SindriErrors.GatewayUnreachable.Code}: Sindri did not answer within {options.CallDeadline.TotalSeconds:0}s ({SindriErrors.GatewayUnreachable.Title})")).ToJsonString(), cancellationToken).ConfigureAwait(false);
            return;
        }

        var reply = ReplyOf(posted, id);
        var initialize = reply["result"] is JsonObject && string.Equals(method, "initialize", StringComparison.Ordinal);
        if (initialize)
        {
            AdvertiseListChanged(reply);
        }
        else if (listing)
        {
            _catalogHash = HashOf(reply);   // what the client holds: the poll compares against it
        }

        await Write(reply.ToJsonString(), cancellationToken).ConfigureAwait(false);
        if (initialize)
        {
            _ = _initialized.TrySetResult();
        }

        if (_recovered)
        {
            _recovered = false;
            await Notify(cancellationToken).ConfigureAwait(false);   // Sindri was away: its tools may have changed
        }
    }

    // The deadline covers discovery, backoff and the response body. A tool can outlive the per-try
    // timeout, but a lost reply must never cause a second invocation.
    private async Task<string?> Post(string body, bool once, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(options.CallDeadline, options.Clock);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
        var delay = options.FirstDelay;
        var failed = false;
        try
        {
            while (true)
            {
                stop.Token.ThrowIfCancellationRequested();
                var (answer, maybeRan) = await TryPost(body, once ? Timeout.InfiniteTimeSpan : options.TryTimeout, stop.Token).ConfigureAwait(false);
                if (answer is not null)
                {
                    _recovered |= failed && !_initialized.Task.IsCompleted;
                    return answer;
                }

                if (once && maybeRan)
                {
                    return null;
                }

                failed = true;
                await Task.Delay(delay, options.Clock, stop.Token).ConfigureAwait(false);
                delay = NextDelay(delay);
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private TimeSpan NextDelay(TimeSpan delay) => TimeSpan.FromTicks(Math.Min(options.MaxDelay.Ticks, delay.Ticks * 2));

    private async Task<(string? Body, bool MaybeRan)> TryPost(string body, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            if (await endpoint(cancellationToken).ConfigureAwait(false) is not { } baseUrl)
            {
                return (null, false);
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl, SindriRoutes.Mcp))
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            request.Headers.Accept.ParseAdd("application/json, text/event-stream");
            foreach (var (name, value) in headers)
            {
                _ = request.Headers.TryAddWithoutValidation(name, value);
            }

            using var timer = new CancellationTokenSource(timeout, options.Clock);
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, attempt.Token).ConfigureAwait(false);
            if (response.StatusCode is >= HttpStatusCode.InternalServerError or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
            {
                return (null, response.StatusCode is not (HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.TooManyRequests));   // 502, 503 and 429: refused before the tool ran
            }

            return (await response.Content.ReadAsStringAsync(attempt.Token).ConfigureAwait(false), true);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException && !cancellationToken.IsCancellationRequested)
        {
            await log.WriteLineAsync($"gateway: try failed: {ex.GetType().Name}").ConfigureAwait(false);   // the type only: a message can name a header
            return (null, ex is not HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError });   // a refused connection never reached the tool; a timeout or a cut stream may have
        }
    }
}
