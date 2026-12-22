using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace Aw.Executor.Host;

// One channel per provider session. Only one outstanding broker exchange at a time.
internal sealed class ExecutorTransport(X509Certificate2 anchor, Stream broker, StreamReader grants)
{
    private bool _suspended;
    private string? _sessionId;
    private string? _protocolVersion;

    // why: a duplicate key would otherwise surface later, as an ArgumentException from JsonObject, and end the process
    internal static readonly JsonDocumentOptions StrictJson = new() { AllowDuplicateProperties = false };

    internal async Task<string> Post(string frame, CancellationToken cancellationToken)
    {
        if (_suspended)
        {
            throw new AuthenticationException();
        }

        using var socket = new TcpClient(AddressFamily.InterNetwork);
        await socket.ConnectAsync(IPAddress.Loopback, 4312, cancellationToken).ConfigureAwait(false);
        await using var tls = new SslStream(socket.GetStream());
        await Authenticate(tls, cancellationToken).ConfigureAwait(false);

        var token = await Grant(cancellationToken).ConfigureAwait(false);
        var (body, eventStream) = await Send(tls, frame, token, cancellationToken).ConfigureAwait(false);
        return Reply(body, eventStream, token);
    }

    // A late answer to a timed-out exchange must never authorize a later frame.
    private async Task<string> Grant(CancellationToken cancellationToken)
    {
        _suspended = true;
        await broker.WriteAsync("AUTHORIZE\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
        var grant = await grants.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (grant is null || !grant.StartsWith("BEARER ", StringComparison.Ordinal) || grant.Length == 7)
        {
            throw new AuthenticationException();
        }

        _suspended = false;
        return grant[7..];
    }

    private string Reply(string body, bool eventStream, string token)
    {
        var reply = string.Empty;
        foreach (var message in eventStream ? EventData(body) : [body])
        {
            if (message.Length == 0)
            {
                continue;
            }

            using var json = JsonDocument.Parse(message, StrictJson);
            if (ContainsGrant(json.RootElement, token))
            {
                throw new AuthenticationException();
            }

            // A stream may carry notifications and server requests before the reply. Only the reply is forwarded.
            if (json.RootElement.ValueKind == JsonValueKind.Object && !json.RootElement.TryGetProperty("method", out _))
            {
                reply = message;
                RememberProtocol(json.RootElement);
            }
        }

        return reply;
    }

    // Only an initialize result names a protocol version.
    private void RememberProtocol(JsonElement reply)
    {
        if (reply.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object
            && result.TryGetProperty("protocolVersion", out var version) && version.ValueKind == JsonValueKind.String)
        {
            _protocolVersion = version.GetString();
        }
    }

    // Server-sent events: the 'data:' lines of one event join with a newline; a blank line ends it.
    private static IEnumerable<string> EventData(string body)
    {
        var data = new List<string>();
        foreach (var line in body.Split('\n').Select(static l => l.TrimEnd('\r')))
        {
            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                data.Add(line[5..].TrimStart());
            }
            else if (line.Length == 0 && data.Count > 0)
            {
                yield return string.Join('\n', data);
                data.Clear();
            }
        }

        if (data.Count > 0)
        {
            yield return string.Join('\n', data);
        }
    }

    private async Task Authenticate(SslStream tls, CancellationToken cancellationToken)
    {
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
        {
            TargetHost = "127.0.0.1",
            AllowTlsResume = false,
            CertificateChainPolicy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.CustomRootTrust,
                CustomTrustStore = { anchor },
                ApplicationPolicy = { new Oid("1.3.6.1.5.5.7.3.1") },
                DisableCertificateDownloads = true,
                RevocationMode = X509RevocationMode.NoCheck,
            },
        }, cancellationToken).ConfigureAwait(false);
    }

    // MCP can carry an error inside a successful HTTP response. Inspect decoded
    // values as well as keys so JSON escaping cannot hide an echoed credential.
    private static bool ContainsGrant(JsonElement value, string token) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()?.Contains(token, StringComparison.Ordinal) == true,
        JsonValueKind.Array => value.EnumerateArray().Any(item => ContainsGrant(item, token)),
        JsonValueKind.Object => value.EnumerateObject().Any(field =>
            field.Name.Contains(token, StringComparison.Ordinal) || ContainsGrant(field.Value, token)),
        JsonValueKind.True or JsonValueKind.False or JsonValueKind.Number or JsonValueKind.Null or JsonValueKind.Undefined => false,
        _ => throw new JsonException(),
    };

    private async Task<(string Body, bool EventStream)> Send(SslStream tls, string frame, string token, CancellationToken cancellationToken)
    {
        // HTTP framing runs over this already authenticated TLS stream. Never let the
        // handler dial again, including after a close between authorization and POST.
        var connected = false;
        using var handler = new SocketsHttpHandler
        {
            UseCookies = false,
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectCallback = (_, _) =>
            {
                if (connected)
                {
                    throw new IOException();
                }

                connected = true;
                return ValueTask.FromResult<Stream>(tls);
            },
        };
        using var client = new HttpClient(handler) { MaxResponseContentBufferSize = 16 * 1024 * 1024, Timeout = Timeout.InfiniteTimeSpan };
        using var request = McpRequest(frame, token);
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();
        if (response.Headers.TryGetValues("Mcp-Session-Id", out var sessions))
        {
            _sessionId = sessions.FirstOrDefault();
        }

        var eventStream = string.Equals(response.Content.Headers.ContentType?.MediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase);
        return (await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false), eventStream);
    }

    private HttpRequestMessage McpRequest(string frame, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri("http://127.0.0.1:4312/mcp"))
        {
            Content = new StringContent(frame, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        if (_sessionId is not null)
        {
            request.Headers.Add("Mcp-Session-Id", _sessionId);
        }

        if (_protocolVersion is not null)
        {
            request.Headers.Add("MCP-Protocol-Version", _protocolVersion);
        }

        return request;
    }
}
