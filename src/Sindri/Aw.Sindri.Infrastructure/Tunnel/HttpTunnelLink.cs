using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>
/// The host's remote listener over HTTP on 127.0.0.1:&lt;local port&gt;, never through a proxy. The pair code travels in a request body and the device token in a
/// header: neither is ever part of a URL, a log line or an error text.
/// </summary>
internal sealed class HttpTunnelLink : ITunnelLink, IDisposable
{
    internal const string PingPath = "/sindri/ping";
    internal const string ReadyPath = "/app/ready";
    internal const string PairPath = "/app/pair";
    internal const string MarkerHeader = "X-Sindri-Remote";
    internal const string Service = "sindri-remote";
    internal const string TokenHeader = "X-Sindri-Token";

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(TunnelJsonContext.Default);

    private readonly HttpClient _client;

    /// <summary>Initializes a new instance of the <see cref="HttpTunnelLink"/> class.</summary>
    /// <param name="handler">The transport, or null for a loopback one (a test passes its own).</param>
    internal HttpTunnelLink(HttpMessageHandler? handler = null)
    {
#pragma warning disable CA2000 // the client owns the handler it is given and disposes it
        _client = new HttpClient(handler ?? Handler(), disposeHandler: true) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 64 * 1024 };
#pragma warning restore CA2000
    }

    /// <summary>The production transport: loopback only, no proxy, and no redirect is followed (a redirect would send the pair code or the token to the URL it names).</summary>
    /// <returns>A new handler.</returns>
    internal static SocketsHttpHandler Handler() => new() { UseProxy = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(2) };

    /// <inheritdoc />
    public async ValueTask<string?> Reached(int localPort, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Url(localPort, ReadyPath));
        using var answer = await Send(request, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            return null;
        }

        var ready = answer.IsSuccessStatusCode ? await Read<ReadyWire>(answer, cancellationToken).ConfigureAwait(false) : null;
        return ready is not null && string.Equals(ready.Service, Service, StringComparison.Ordinal) ? ready.InstallId : string.Empty;
    }

    /// <inheritdoc />
    public async ValueTask<Result<PairedLink>> Pair(int localPort, PairCode code, string deviceName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        using var request = new HttpRequestMessage(HttpMethod.Post, Url(localPort, PairPath));
        request.Content = new ByteArrayContent(AwJson.Serialize(new PairBodyWire(code.Value, deviceName, "bearer"), _json)) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };
        request.Headers.Add(MarkerHeader, "1");
        using var answer = await Send(request, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            return NoAnswer(localPort);
        }

        var paired = answer.IsSuccessStatusCode ? await Read<PairedWire>(answer, cancellationToken).ConfigureAwait(false) : null;
        return paired is { DeviceId.Length: > 0, Token: { Length: > 0 } token }
            ? new PairedLink(paired.DeviceId, new DeviceToken(token))
            : SindriErrors.RemoteAnswerUnreadable.With(string.Create(CultureInfo.InvariantCulture, $"the host answered the pairing with HTTP {(int)answer.StatusCode} (fix: update Sindri on the host to this build, then connect again)"));
    }

    /// <inheritdoc />
    public async ValueTask<Result<Ping>> Check(int localPort, DeviceToken token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        using var request = new HttpRequestMessage(HttpMethod.Get, Url(localPort, PingPath));
        request.Headers.Add(TokenHeader, token.Value);
        using var answer = await Send(request, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            return NoAnswer(localPort);
        }

        if (answer.StatusCode == HttpStatusCode.Unauthorized)   // 401 = unknown or revoked credential (SND-REMOTE-001); a 403 is a closed route or a bad header, never a revoke
        {
            return SindriErrors.DeviceRevoked.With("this computer's access ended on the host: it was revoked there, or unused for 30 days (fix: pair again by running 'sindri remote connect <host>' yourself)");
        }

        var who = answer.IsSuccessStatusCode ? await Read<Ping>(answer, cancellationToken).ConfigureAwait(false) : null;
        return who is not null
            ? who
            : SindriErrors.TunnelFailed.With(string.Create(CultureInfo.InvariantCulture, $"the host answered the probe with HTTP {(int)answer.StatusCode}"));
    }

    /// <inheritdoc />
    public void Dispose() => _client.Dispose();

    private static Uri Url(int port, string path) => new(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}{path}"));

    private static Error NoAnswer(int port) => SindriErrors.TunnelFailed.With(string.Create(CultureInfo.InvariantCulture, $"nothing answered through the tunnel on 127.0.0.1:{port}"));

    // Null when nothing answered: a refused connection, a reset, or the 5 s cap. The caller's own cancel still throws.
    private async ValueTask<HttpResponseMessage?> Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await _client.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private static async ValueTask<T?> Read<T>(HttpResponseMessage answer, CancellationToken cancellationToken)
        where T : class
    {
        var bytes = await answer.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var read = AwJson.Deserialize<T>(bytes, _json);
        return read.IsError ? null : read.Value;
    }
}
