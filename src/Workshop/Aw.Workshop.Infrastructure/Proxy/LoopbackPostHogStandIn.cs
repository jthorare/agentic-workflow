using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Aw.Redaction;

namespace Aw.Workshop.Infrastructure.Proxy;

internal sealed class LoopbackPostHogStandIn : IAsyncDisposable
{
    private const int DefaultCapacity = 500;
    private const string DecideBody = """{"config":{"enable_collect_everything":false},"featureFlags":{},"featureFlagPayloads":{},"sessionRecording":false,"errorsWhileComputingFlags":false}""";
    private const string OkBody = """{"status":1}""";
    private const string NotFoundBody = """{"status":0}""";
    private static readonly SimpleHttpResponse _decideResponse = new(200, "OK", DecideBody, "application/json; charset=utf-8", CloseConnection: false);
    private static readonly SimpleHttpResponse _okResponse = new(200, "OK", OkBody, "application/json; charset=utf-8", CloseConnection: false);
    private static readonly SimpleHttpResponse _notFoundResponse = new(404, "Not Found", NotFoundBody, "application/json; charset=utf-8", CloseConnection: false);
    private static readonly SimpleHttpResponse _optionsResponse = new(204, "No Content", string.Empty, "text/plain; charset=utf-8", CloseConnection: false);
    private static readonly SimpleHttpResponse _forbiddenResponse = new(403, "Forbidden", "Forbidden");

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly SocketTracker _sockets = new();
    private readonly IRedactor _redactor;
    private readonly Lock _eventsGate = new();
    private readonly string[] _events;
    private readonly Task _acceptLoop;
    private int _head;
    private int _count;
    private int _disposed;

    internal LoopbackPostHogStandIn(IRedactor redactor, int port = 0, int capacity = DefaultCapacity)
    {
        _redactor = redactor ?? throw new ArgumentNullException(nameof(redactor));
        _events = new string[capacity >= 1 ? capacity : DefaultCapacity];
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        Url = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{Port}");
        EnvironmentVariables = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["POSTHOG_HOST"] = Url,
            ["VITE_PUBLIC_POSTHOG_HOST"] = Url,
        }.AsReadOnly();
        _acceptLoop = Task.Run(AcceptLoopAsync, _cts.Token);
    }

    internal int Port { get; }

    internal string Url { get; }

    internal IReadOnlyDictionary<string, string> EnvironmentVariables { get; }

    internal IReadOnlyList<string> EventsSnapshot()
    {
        lock (_eventsGate)
        {
            var result = new string[_count];
            for (var i = 0; i < _count; i++)
            {
                result[i] = _events[(_head + i) % _events.Length];
            }

            return result;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, value: 1) != 0)
        {
            return;
        }

        await _cts.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        _listener.Dispose();
        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            _ = ex;
        }

        await _sockets.CloseAllAndDrainAsync().ConfigureAwait(false);
        _cts.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                break;
            }

            var socketId = _sockets.TrackSocket(client);
            if (socketId == 0)
            {
                continue;
            }

            _sockets.RunTracked(() => ServeClientAsync(client, socketId));
        }
    }

    private async Task ServeClientAsync(TcpClient client, long socketId)
    {
        using (client)
        {
            try
            {
                using var stream = new BufferedSocketStream(client.GetStream());
                await ProcessConnectionAsync(stream, _cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidDataException or OperationCanceledException or ObjectDisposedException)
            {
                _ = ex;
            }
            finally
            {
                _sockets.ReleaseSocket(socketId);
            }
        }
    }

    private async Task ProcessConnectionAsync(BufferedSocketStream stream, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var head = await HttpWire.ReadRequestHeadAsync(stream, cancellationToken).ConfigureAwait(false);
            if (head is null)
            {
                return;
            }

            if (!ProxyAuth.IsValidHost(head, new IPEndPoint(IPAddress.Loopback, Port)))
            {
                await HttpWire.WriteSimpleResponseAsync(stream.Inner, _forbiddenResponse, extraHeaders: null, cancellationToken).ConfigureAwait(false);
                return;
            }

            var body = await HttpWire.ReadRequestBodyAsync(stream, head, HttpWire.MaxRequestBodyBytes, cancellationToken).ConfigureAwait(false);
            var cors = BuildCorsHeaders(head);
            var response = RouteRequest(head, body);
            await HttpWire.WriteSimpleResponseAsync(stream.Inner, response, cors, cancellationToken).ConfigureAwait(false);
            if (head.WantsClose())
            {
                return;
            }
        }
    }

    private SimpleHttpResponse RouteRequest(HttpRequestHead head, byte[] body)
    {
        if (string.Equals(head.Method, "OPTIONS", StringComparison.OrdinalIgnoreCase))
        {
            return _optionsResponse;
        }

        var path = NormalizeRoute(head.Target);
        if (string.Equals(path, "/decide", StringComparison.OrdinalIgnoreCase))
        {
            return _decideResponse;
        }

        if (string.Equals(path, "/e", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/capture", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "/batch", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var rawName in PostHogPayloadParser.ExtractEventNames(head, body))
            {
                RecordScrubbedEventName(rawName);
            }

            return _okResponse;
        }

        return _notFoundResponse;
    }

    private void RecordScrubbedEventName(string rawName)
    {
        var scrubbed = _redactor.Scrub(rawName).Text;
        var clean = new string([.. scrubbed.Where(static c => !char.IsControl(c))]).Trim();
        if (clean.Length == 0)
        {
            return;
        }

        lock (_eventsGate)
        {
            if (_count < _events.Length)
            {
                _events[(_head + _count) % _events.Length] = clean;
                _count++;
            }
            else
            {
                _events[_head] = clean;
                _head = (_head + 1) % _events.Length;
            }
        }
    }

    private static string NormalizeRoute(string target)
    {
        var q = target.IndexOf('?', StringComparison.Ordinal);
        var path = q >= 0 ? target[..q] : target;
        return path.Length > 1 ? path.TrimEnd('/') : path;
    }

    private static List<KeyValuePair<string, string>>? BuildCorsHeaders(HttpRequestHead head)
    {
        if (!TryGetStrictLoopbackOrigin(head, out var origin))
        {
            return null;
        }

        return
        [
            new("Access-Control-Allow-Origin", origin),
            new("Access-Control-Allow-Methods", "GET, POST, OPTIONS"),
            new("Access-Control-Allow-Headers", "Content-Type"),
        ];
    }

    internal static bool TryGetStrictLoopbackOrigin(HttpRequestHead head, out string origin)
    {
        origin = string.Empty;
        if (!head.TryGetSingleHeader("Origin", out var raw) || string.IsNullOrEmpty(raw))
        {
            return false;
        }

        if (raw.Any(static c => char.IsControl(c) || char.IsWhiteSpace(c)) || !raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!IsStrictLoopbackAuthority(raw["http://".Length..]))
        {
            return false;
        }

        origin = raw;
        return true;
    }

    private static bool IsStrictLoopbackAuthority(string authority)
    {
        if (authority.IndexOfAny(['@', '/', '?', '#']) >= 0)
        {
            return false;
        }

        var colon = authority.LastIndexOf(':');
        if (colon <= 0 || colon == authority.Length - 1)
        {
            return false;
        }

        var host = authority[..colon];
        var validHost = string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "127.0.0.1", StringComparison.Ordinal);
        return validHost
            && int.TryParse(authority[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            && port is >= 1 and <= 65_535;
    }
}
