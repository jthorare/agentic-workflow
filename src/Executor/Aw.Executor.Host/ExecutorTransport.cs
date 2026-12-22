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

        // A late answer to a timed-out exchange must never authorize a later frame.
        _suspended = true;
        await broker.WriteAsync("AUTHORIZE\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
        var grant = await grants.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (grant is null || !grant.StartsWith("BEARER ", StringComparison.Ordinal) || grant.Length == 7)
        {
            throw new AuthenticationException();
        }

        _suspended = false;
        var token = grant[7..];
        var body = await Send(tls, frame, token, cancellationToken).ConfigureAwait(false);
        if (body.Length != 0)
        {
            using var json = JsonDocument.Parse(body);
            if (ContainsGrant(json.RootElement, token))
            {
                throw new AuthenticationException();
            }
        }

        return body;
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

    private static async Task<string> Send(SslStream tls, string frame, string token, CancellationToken cancellationToken)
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
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("http://127.0.0.1:4312/mcp"))
        {
            Content = new StringContent(frame, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }
}
