using System.Net.Http.Headers;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop.HttpSurface;

namespace Aw.Sindri.Infrastructure.Workshop.HttpSurface;

/// <summary>Bounded non-redirecting SSRF-guarded HTTP transport for <see cref="HttpSurfaceRunner"/> (0 WebViews).</summary>
internal sealed class LoopbackHttpSurfaceTransport : IHttpSurfaceTransport, IDisposable
{
    internal const int MaxResponseBytes = 1_048_576;
    private static readonly TimeSpan _defaultTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _client;
    private readonly TimeProvider _clock;
    private readonly bool _ownsClient;

    internal LoopbackHttpSurfaceTransport(TimeProvider clock, HttpClient? client = null)
    {
        _clock = clock;
        _ownsClient = client is null;
        _client = client ?? CreateClient();
    }

    public async ValueTask<Result<HttpSurfaceReply>> Send(HttpSurfaceTarget target, HttpSurfaceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(request);
        var built = BuildMessage(target, request);
        if (built.IsError)
        {
            return built.Error;
        }

        var started = _clock.GetTimestamp();
        using var message = built.Value;
        try
        {
            using var response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            var body = await ReadBoundedAsync(response.Content, cancellationToken).ConfigureAwait(false);
            var traceparent = ReadHeader(response.Headers, "traceparent");
            var elapsed = _clock.GetElapsedTime(started).TotalMilliseconds;
            return new HttpSurfaceReply((int)response.StatusCode, elapsed, body, traceparent);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException)
        {
            return SindriErrors.WorkshopHttpInvalid.With($"HTTP surface request to '{target.BaseUrl}{request.Path}' failed: {e.Message}");
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }

#pragma warning disable CA2000 // why: HttpClient owns the handler via disposeHandler: true
    private static HttpClient CreateClient() =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false, ConnectCallback = HttpSurfaceIpGuard.ConnectValidatedAsync }, disposeHandler: true) { Timeout = _defaultTimeout };
#pragma warning restore CA2000

    private static Result<HttpRequestMessage> BuildMessage(HttpSurfaceTarget target, HttpSurfaceRequest request)
    {
        if (!Uri.TryCreate(target.BaseUrl, UriKind.Absolute, out var baseUri)
            || baseUri.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(baseUri.UserInfo))
        {
            return SindriErrors.WorkshopHttpInvalid.With("target URL must be http:// or https:// without embedded credentials");
        }

        if (HasForbiddenHeader(request.Headers))
        {
            return SindriErrors.WorkshopHttpInvalid.With("caller-supplied Host or X-Sindri-Workshop-Token headers are refused");
        }

        return CreateRequestMessage(target, request);
    }

    private static HttpRequestMessage CreateRequestMessage(HttpSurfaceTarget target, HttpSurfaceRequest request)
    {
        var url = target.BaseUrl.TrimEnd('/') + request.Path;
        var message = new HttpRequestMessage(new HttpMethod(request.Method.Trim().ToUpperInvariant()), url);
        message.Options.Set(HttpSurfaceIpGuard.OwnedOptionKey, target.Tier == HttpTrustTier.Owned);
        if (target.Tier == HttpTrustTier.Owned && !string.IsNullOrWhiteSpace(target.AuthToken))
        {
            _ = message.Headers.TryAddWithoutValidation("X-Sindri-Workshop-Token", target.AuthToken);
        }

        ApplyHeaders(message, request.Headers);
        if (!string.IsNullOrEmpty(request.Body))
        {
            message.Content = new StringContent(request.Body, Encoding.UTF8, "application/json");
        }

        return message;
    }

    private static void ApplyHeaders(HttpRequestMessage message, IReadOnlyDictionary<string, string>? headers)
    {
        if (headers is null)
        {
            return;
        }

        foreach (var (name, value) in headers)
        {
            _ = message.Headers.TryAddWithoutValidation(name, value);
        }
    }

    private static bool HasForbiddenHeader(IReadOnlyDictionary<string, string>? headers) =>
        headers is not null
        && headers.Keys.Any(static k => string.Equals(k, "Host", StringComparison.OrdinalIgnoreCase)
            || string.Equals(k, "X-Sindri-Workshop-Token", StringComparison.OrdinalIgnoreCase));

    private static string? ReadHeader(HttpResponseHeaders headers, string name) =>
        headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static async Task<string> ReadBoundedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            var total = 0;
            while (total < MaxResponseBytes)
            {
                var toRead = Math.Min(chunk.Length, MaxResponseBytes - total);
                var read = await stream.ReadAsync(chunk.AsMemory(0, toRead), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                total += read;
            }

            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
    }
}
