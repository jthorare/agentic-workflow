using System.Globalization;
using System.Net.Http.Headers;
using Aw.Kernel;
using Aw.Kernel.Json;

namespace Aw.Embeddings;

/// <summary>
/// Ollama on the loopback address (spec §5.6): an IP-literal URL, no proxy, no redirect, never a cloud model, and the pinned
/// model must be installed with the pinned digest (when a digest is set); it never pulls. Texts go in batches of 32 with
/// truncate off by default (halving once on context-length errors), or with optional pre-truncation and per-item empty-vector
/// refusal markers via <see cref="OllamaOptions"/>. Errors carry codes and counts only, never what the server said.
/// </summary>
public sealed partial class OllamaEmbedder : IEmbedder, IDisposable
{
    /// <summary>The batch size.</summary>
    public const int BatchSize = 32;

    private const string EmbedPath = "/api/embed";
    private const string TagsPath = "/api/tags";
    private const string Sha256Prefix = "sha256:";
    private const string ContextLengthMessage = "exceeds the context length";

    private static readonly TimeSpan _probeTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _embedTimeout = TimeSpan.FromMinutes(10);

    private readonly OllamaOptions _options;
    private readonly HttpClient _http;
    private bool _verified;

#pragma warning disable CA2000 // the HttpClient owns the handler and this class disposes the HttpClient
    /// <summary>Makes an embedder over a loopback-only client with no proxy and no redirects.</summary>
    /// <param name="options">The default server, model and pin.</param>
    public OllamaEmbedder(OllamaOptions options)
        : this(options, new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
    }
#pragma warning restore CA2000

    /// <summary>Makes an embedder over a caller-supplied HTTP message handler (for tests and custom loopback transports).</summary>
    /// <param name="options">The default server, model and pin.</param>
    /// <param name="handler">The HTTP message handler; disposed with this embedder.</param>
    public OllamaEmbedder(OllamaOptions options, HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(handler);
        _options = options;
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 64 * 1024 * 1024 };
    }

    /// <summary>Whether a URL is an http URL on 127.0.0.1 or [::1] with no credentials.</summary>
    /// <param name="url">The URL.</param>
    /// <returns>True when it is.</returns>
    public static bool IsLoopbackUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
            && uri.UserInfo.Length == 0
            && (string.Equals(uri.Host, "127.0.0.1", StringComparison.Ordinal) || string.Equals(uri.Host, "[::1]", StringComparison.Ordinal));
    }

    /// <inheritdoc />
    public async ValueTask<Result<Unit>> Probe(CancellationToken cancellationToken)
    {
        var probe = await Probe(_options, cancellationToken).ConfigureAwait(false);
        if (probe.IsSuccess)
        {
            _verified = true;
        }

        return probe;
    }

    /// <summary>Checks that <paramref name="options"/> points at a loopback server with the requested model installed (and matching its pinned digest, when set).</summary>
    /// <param name="options">The per-call target, model and optional digest pin.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Success, AW-EMBEDDINGS-003 (target refused), 004 (server failed) or 005 (model missing or not the pinned digest).</returns>
    public async ValueTask<Result<Unit>> Probe(OllamaOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (CheckTarget(options) is { } refused)
        {
            return refused;
        }

        var response = await Send(new Uri(new Uri(options.Url), TagsPath), body: null, _probeTimeout, cancellationToken).ConfigureAwait(false);
        if (response.IsError)
        {
            return response.Error;
        }

        var tags = Parse<TagsResponse>(response.Value.Body);
        if (tags.IsError || response.Value.Status != 200)
        {
            return Failed(response.Value.Status == 200 ? "the embedding server answered an unexpected shape" : Status(response.Value.Status));
        }

        return CheckInstalled(tags.Value, options) is { } mismatch ? mismatch : Unit.Value;
    }

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> Embed(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(texts);
        if (CheckTarget(_options) is { } refused)
        {
            return refused;
        }

        if (texts.Count == 0)
        {
            return Results.Success<IReadOnlyList<ReadOnlyMemory<float>>>([]);
        }

        if (!_verified && await Probe(cancellationToken).ConfigureAwait(false) is { IsError: true } probe)
        {
            return probe.Error;
        }

        return await EmbedCore(_options, texts, onItemRefused: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Embeds texts using per-call <paramref name="options"/> without caching probe state.</summary>
    /// <param name="options">The per-call target, model, truncation and refusal options.</param>
    /// <param name="texts">The texts to embed, in order.</param>
    /// <param name="cancellationToken">Cancels the call; cancellation is thrown, not returned.</param>
    /// <returns>One vector per text (empty when refused under <see cref="OllamaOptions.RefusedAsEmpty"/>); AW-EMBEDDINGS-001, 003 or 004.</returns>
    public ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> Embed(OllamaOptions options, IReadOnlyList<string> texts, CancellationToken cancellationToken)
        => Embed(options, texts, onItemRefused: null, cancellationToken);

    /// <summary>Embeds texts using per-call <paramref name="options"/> without caching probe state, invoking <paramref name="onItemRefused"/> for each refused item index.</summary>
    /// <param name="options">The per-call target, model, truncation and refusal options.</param>
    /// <param name="texts">The texts to embed, in order.</param>
    /// <param name="onItemRefused">Optional callback invoked with the zero-based input index whenever an item is refused under <see cref="OllamaOptions.RefusedAsEmpty"/>.</param>
    /// <param name="cancellationToken">Cancels the call; cancellation is thrown, not returned.</param>
    /// <returns>One vector per text (empty when refused under <see cref="OllamaOptions.RefusedAsEmpty"/>); AW-EMBEDDINGS-001, 003 or 004.</returns>
    public async ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> Embed(
        OllamaOptions options,
        IReadOnlyList<string> texts,
        Action<int>? onItemRefused,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(texts);
        if (CheckTarget(options) is { } refused)
        {
            return refused;
        }

        if (texts.Count == 0)
        {
            return Results.Success<IReadOnlyList<ReadOnlyMemory<float>>>([]);
        }

        return await EmbedCore(options, texts, onItemRefused, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => _http.Dispose();

    private static bool SameDigest(string? installed, string pinned)
        => installed is not null && string.Equals(WithoutPrefix(installed), WithoutPrefix(pinned), StringComparison.OrdinalIgnoreCase);

    private static string WithoutPrefix(string digest) => digest.StartsWith(Sha256Prefix, StringComparison.OrdinalIgnoreCase) ? digest[Sha256Prefix.Length..] : digest;

    private static Error Failed(string what) => EmbeddingsErrors.ServerFailed.With(what);

    private static string Status(int code) => "the embedding server answered " + code.ToString(CultureInfo.InvariantCulture);

    private static Result<T> Parse<T>(byte[] body) => AwJson.Deserialize<T>(body, OllamaWire.Options);

    private static Error? CheckInstalled(TagsResponse tags, OllamaOptions options)
    {
        var installed = (tags.Models ?? []).FirstOrDefault(m => string.Equals(m.Name, options.Model, StringComparison.Ordinal));
        if (installed is null)
        {
            return EmbeddingsErrors.PinMismatch.With("the embedding model is not installed; run scripts/install-deps.sh");
        }

        if (string.IsNullOrEmpty(options.Digest))
        {
            return null;
        }

        return SameDigest(installed.Digest, options.Digest)
            ? null
            : EmbeddingsErrors.PinMismatch.With("the embedding model's digest is not the pinned one; run scripts/install-deps.sh");
    }

    private static Error? CheckTarget(OllamaOptions options)
        => !IsLoopbackUrl(options.Url)
            ? EmbeddingsErrors.TargetRefused.With("the embedding URL must be http://127.0.0.1 or http://[::1], with no credentials")
            : options.Model.Length == 0 || options.Model.Contains("cloud", StringComparison.OrdinalIgnoreCase)
                ? EmbeddingsErrors.TargetRefused.With("the embedding model must be a local model, never a cloud model")
                : null;

    private async ValueTask<Result<Reply>> Send(Uri uri, EmbedRequest? body, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, uri);
            if (body is not null)
            {
                request.Content = new ByteArrayContent(AwJson.Serialize(body, OllamaWire.Options));
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }

            using var response = await _http.SendAsync(request, limit.Token).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(limit.Token).ConfigureAwait(false);
            return new Reply((int)response.StatusCode, bytes);
        }
        catch (HttpRequestException)
        {
            return Failed("the embedding server did not answer");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failed("the embedding server timed out");
        }
    }

    private readonly record struct Reply(int Status, byte[] Body);
}
