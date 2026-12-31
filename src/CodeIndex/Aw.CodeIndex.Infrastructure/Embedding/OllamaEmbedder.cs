using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.Embeddings;
using Aw.Kernel;
using ICodeIndexEmbedder = Aw.CodeIndex.Core.Ports.IEmbedder;
using SharedOllamaEmbedder = Aw.Embeddings.OllamaEmbedder;

namespace Aw.CodeIndex.Infrastructure.Embedding;

/// <summary>
/// Thin CodeIndex adapter over <see cref="SharedOllamaEmbedder"/> (spec §5.6): preserves lockfile pin semantics,
/// fail-fast loopback and cloud-model checks, 2,500-character pre-truncation, per-item empty-vector refusal markers,
/// unpinned custom models, and <see cref="CodeIndexErrors"/> mapping.
/// </summary>
internal sealed class OllamaEmbedder : ICodeIndexEmbedder, IDisposable
{
    /// <summary>The model and digest in context/code-index.lock.</summary>
    internal static readonly ModelPin DefaultPin = new("nomic-embed-text:latest", "sha256:0a109f422b47e3a30ba2b10eca18548e944e8a23073ee3f3e947efcf3c45e59f");

    /// <summary>One text is cut at this many characters before it is sent: dense code runs 2 to 3 characters per token, and the model's context is 2,048 tokens (#3128).</summary>
    internal const int InputMaxCharacters = 2_500;

    private readonly SharedOllamaEmbedder _client;
    private readonly ModelPin _pin;

    public OllamaEmbedder()
    {
        _pin = DefaultPin;
        _client = new SharedOllamaEmbedder(DefaultOptions(DefaultPin));
    }

    internal OllamaEmbedder(ModelPin pin, HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(pin);
        ArgumentNullException.ThrowIfNull(handler);
        _pin = pin;
        _client = new SharedOllamaEmbedder(DefaultOptions(pin), handler);
    }

    public string ModelFor(EmbeddingsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Model ?? _pin.Name;
    }

    public string IdentityFor(EmbeddingsSettings settings)
    {
        var model = ModelFor(settings);
        return string.Equals(model, _pin.Name, StringComparison.Ordinal) ? model + "@" + _pin.Digest : model;
    }

    public async ValueTask<Result<Unit>> Probe(EmbeddingsSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (EmbeddingTarget.Check(settings) is { } refused)
        {
            return refused;
        }

        var result = await _client.Probe(OptionsFor(settings), cancellationToken).ConfigureAwait(false);
        return result.IsError ? MapError(result.Error) : Unit.Value;
    }

    public async ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> Embed(EmbeddingsSettings settings, IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(texts);
        if (EmbeddingTarget.Check(settings) is { } refused)
        {
            return refused;
        }

        if (texts.Count == 0)
        {
            return Results.Success<IReadOnlyList<ReadOnlyMemory<float>>>([]);
        }

        var result = await _client.Embed(OptionsFor(settings), texts, cancellationToken).ConfigureAwait(false);
        return result.IsError ? MapError(result.Error) : result;
    }

    public void Dispose() => _client.Dispose();

    private static OllamaOptions DefaultOptions(ModelPin pin) => new(CodeIndexSettings.DefaultEmbeddingsUrl, pin.Name, pin.Digest)
    {
        Truncate = true,
        MaxInputChars = InputMaxCharacters,
        RefusedAsEmpty = true,
    };

    private static Error MapError(Error error) => error.Code switch
    {
        var code when string.Equals(code, EmbeddingsErrors.TargetRefused.Code, StringComparison.Ordinal) => CodeIndexErrors.EmbeddingTargetRefused.With(error.Message),
        var code when string.Equals(code, EmbeddingsErrors.PinMismatch.Code, StringComparison.Ordinal) => CodeIndexErrors.PinMismatch.With(error.Message),
        _ => CodeIndexErrors.EmbeddingServerFailed.With(error.Message),
    };

    private OllamaOptions OptionsFor(EmbeddingsSettings settings)
    {
        var model = ModelFor(settings);
        // Only the pinned model has a digest to hold it to; any other model the profile names just has to be installed.
        var digest = string.Equals(model, _pin.Name, StringComparison.Ordinal) ? _pin.Digest : null;
        return new OllamaOptions(settings.Url, model, digest)
        {
            Truncate = true,
            MaxInputChars = InputMaxCharacters,
            RefusedAsEmpty = true,
        };
    }
}
