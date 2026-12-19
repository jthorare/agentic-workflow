using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Mcp;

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
internal sealed class McpGatewayBridge(Func<CancellationToken, ValueTask<Uri?>> endpoint, HttpMessageHandler handler, McpGatewayOptions options, IReadOnlyDictionary<string, string> headers, TextWriter log) : IDisposable
{
    private const int Unreachable = -32001;
    private const int ParseError = -32700;
    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly HttpClient _http = new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    private TextWriter? _out;
    private volatile bool _initialized;
    private volatile bool _recovered;
    private string? _catalogHash;

    /// <summary>Releases the HTTP client and the write gate (the handler stays the caller's).</summary>
    public void Dispose()
    {
        _http.Dispose();
        _write.Dispose();
    }

    /// <summary>Reads messages from <paramref name="input"/> until it ends, answering each on <paramref name="output"/>.</summary>
    /// <param name="input">The client's stdout: one JSON-RPC message per line.</param>
    /// <param name="output">The client's stdin: one JSON-RPC message per line.</param>
    /// <param name="cancellationToken">Ends the bridge (SIGTERM).</param>
    /// <returns>0 once input ended and every answer was written.</returns>
    public async Task<int> Run(TextReader input, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        _out = output;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var watcher = Task.Run(() => Watch(stop.Token), CancellationToken.None);
        List<Task> pending = [];
        try
        {
            while (await input.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                if (line.Length > 0)
                {
                    pending.Add(Handle(line, cancellationToken));
                }

                _ = pending.RemoveAll(static t => t.IsCompleted);
            }
        }
        catch (OperationCanceledException)
        {
            // SIGTERM: stop reading, finish below
        }

        await Task.WhenAll(pending).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
        await watcher.ConfigureAwait(false);
        return 0;
    }

    private async Task Handle(string line, CancellationToken cancellationToken)
    {
        JsonNode? message;
        try
        {
            message = JsonNode.Parse(line);
        }
        catch (System.Text.Json.JsonException)
        {
            await Write(ErrorFrame(id: null, ParseError, "SND-GW-001: the line is not JSON").ToJsonString(), cancellationToken).ConfigureAwait(false);
            return;
        }

        if (message is not JsonObject frame || frame["method"] is not JsonValue method)
        {
            return;   // a client's reply to a server request: the stateless endpoint sends none
        }

        var name = method.GetValue<string>();
        if (frame["id"] is null)
        {
            _ = await Post(line, cancellationToken).ConfigureAwait(false);   // a notification: forwarded, no answer expected
            return;
        }

        await Answer(frame, name, line, cancellationToken).ConfigureAwait(false);
    }

    private async Task Answer(JsonObject frame, string method, string line, CancellationToken cancellationToken)
    {
        var posted = await Post(line, cancellationToken).ConfigureAwait(false);
        var id = frame["id"]?.DeepClone();
        if (posted is null)
        {
            await Write(ErrorFrame(id, Unreachable, string.Create(CultureInfo.InvariantCulture, $"{SindriErrors.GatewayUnreachable.Code}: Sindri did not answer within {options.CallDeadline.TotalSeconds:0}s ({SindriErrors.GatewayUnreachable.Title})")).ToJsonString(), cancellationToken).ConfigureAwait(false);
            return;
        }

        var reply = ReplyOf(posted, id);
        if (string.Equals(method, "initialize", StringComparison.Ordinal))
        {
            AdvertiseListChanged(reply);
            _initialized = true;
        }
        else if (string.Equals(method, "tools/list", StringComparison.Ordinal))
        {
            _catalogHash = HashOf(reply);   // what the client holds: the poll compares against it
        }

        await Write(reply.ToJsonString(), cancellationToken).ConfigureAwait(false);
        if (_recovered)
        {
            _recovered = false;
            await Notify(cancellationToken).ConfigureAwait(false);   // Sindri was away: its tools may have changed
        }
    }

    // The JSON-RPC reply in a POST body: plain JSON, or an event stream whose last 'data:' frame names the id.
    private static JsonObject ReplyOf(string body, JsonNode? id)
    {
        foreach (var candidate in Candidates(body))
        {
            try
            {
                if (JsonNode.Parse(candidate) is JsonObject reply && reply["id"] is not null)
                {
                    return reply;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // not a frame: try the next
            }
        }

        return ErrorFrame(id, -32603, "SND-GW-003: Sindri's answer was not a JSON-RPC reply");
    }

    private static List<string> Candidates(string body)
    {
        var data = body.Split('\n').Select(static l => l.TrimEnd('\r')).Where(static l => l.StartsWith("data:", StringComparison.Ordinal)).Select(static l => l[5..].TrimStart()).Reverse().ToList();
        return data.Count > 0 ? data : [body];
    }

    private static void AdvertiseListChanged(JsonObject reply)
    {
        if (reply["result"] is JsonObject result)
        {
            var capabilities = result["capabilities"] as JsonObject ?? [];
            var tools = capabilities["tools"] as JsonObject ?? [];
            tools["listChanged"] = true;
            capabilities["tools"] = tools;
            result["capabilities"] = capabilities;
        }
    }

    private static JsonObject ErrorFrame(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };

    // POSTs the message, retrying while Sindri is unreachable or restarting; null when the deadline passes.
    private async Task<string?> Post(string body, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var delay = options.FirstDelay;
        var failed = false;
        while (!cancellationToken.IsCancellationRequested)
        {
            if (await TryPost(body, cancellationToken).ConfigureAwait(false) is { } answer)
            {
                _recovered |= failed;
                return answer;
            }

            failed = true;
            if (DateTimeOffset.UtcNow - started + delay > options.CallDeadline)
            {
                return null;
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            delay = TimeSpan.FromTicks(Math.Min(options.MaxDelay.Ticks, delay.Ticks * 2));
        }

        return null;
    }

    private async Task<string?> TryPost(string body, CancellationToken cancellationToken)
    {
        try
        {
            if (await endpoint(cancellationToken).ConfigureAwait(false) is not { } baseUrl)
            {
                return null;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl, McpEndpoint.Path)) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Accept.ParseAdd("application/json, text/event-stream");
            foreach (var (name, value) in headers)
            {
                _ = request.Headers.TryAddWithoutValidation(name, value);
            }

            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            attempt.CancelAfter(options.TryTimeout);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, attempt.Token).ConfigureAwait(false);
            if (response.StatusCode is >= HttpStatusCode.InternalServerError or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
            {
                return null;
            }

            return await response.Content.ReadAsStringAsync(attempt.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException && !cancellationToken.IsCancellationRequested)
        {
            await log.WriteLineAsync($"gateway: try failed: {ex.GetType().Name}").ConfigureAwait(false);   // the type only: a message can name a header
            return null;
        }
    }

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
                    await Poll(cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the bridge ends
        }
    }

    private async Task Poll(CancellationToken cancellationToken)
    {
        var answer = await TryPost("{\"jsonrpc\":\"2.0\",\"id\":\"gw-poll\",\"method\":\"tools/list\"}", cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            _recovered = true;
            return;
        }

        var hash = HashOf(ReplyOf(answer, id: null));
        var changed = _recovered || (_catalogHash is not null && !string.Equals(_catalogHash, hash, StringComparison.Ordinal));
        _catalogHash = hash;
        _recovered = false;
        if (changed)
        {
            await Notify(cancellationToken).ConfigureAwait(false);
        }
    }

    private static string HashOf(JsonObject reply) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reply["result"]?.ToJsonString() ?? string.Empty)));

    private Task Notify(CancellationToken cancellationToken) => Write("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/tools/list_changed\"}", cancellationToken);

    private async Task Write(string frame, CancellationToken cancellationToken)
    {
        await _write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _out!.WriteAsync(frame + "\n").ConfigureAwait(false);   // why: Run sets the writer before any message is read
            await _out.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _write.Release();
        }
    }
}
