using Aw.Kernel;

namespace Aw.Embeddings;

public sealed partial class OllamaEmbedder
{
    private static bool IsContextLength(Reply reply)
        => reply.Status == 400
            && Parse<ErrorResponse>(reply.Body) is { IsSuccess: true } parsed
            && parsed.Value.Error?.Contains(ContextLengthMessage, StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsInputRejected(Reply reply) => reply.Status is 400 or 413 or 422;

    private static Result<IReadOnlyList<ReadOnlyMemory<float>>> Vectors(Reply reply, int expected)
    {
        if (reply.Status != 200)
        {
            return Failed(Status(reply.Status));
        }

        var parsed = Parse<EmbedResponse>(reply.Body);
        var vectors = parsed.IsSuccess ? parsed.Value.Embeddings : null;
        return vectors is null || vectors.Length != expected || vectors.Any(v => v.Length == 0 || v.Length != vectors[0].Length)
            ? Failed("the embedding server answered an unexpected shape")
            : Results.Success<IReadOnlyList<ReadOnlyMemory<float>>>([.. vectors.Select(v => (ReadOnlyMemory<float>)v)]);
    }

    private static IReadOnlyList<string> Prepare(IReadOnlyList<string> texts, int? maxChars)
        => maxChars is { } limit ? [.. texts.Select(t => Cut(t, limit))] : texts;

    private static string Cut(string text, int maxChars)
    {
        if (text.Length <= maxChars)
        {
            return text;
        }

        var cut = char.IsHighSurrogate(text[maxChars - 1]) ? maxChars - 1 : maxChars;
        return text[..cut];
    }

    private static string FirstHalf(string text)
    {
        var cut = text.Length / 2;
        return cut > 0 && char.IsHighSurrogate(text[cut - 1]) ? text[..(cut - 1)] : text[..cut];
    }

    private static bool HasMismatchedDimensions(List<ReadOnlyMemory<float>> vectors)
    {
        var expected = 0;
        foreach (var vector in vectors)
        {
            if (vector.Length == 0)
            {
                continue;
            }

            if (expected == 0)
            {
                expected = vector.Length;
            }
            else if (vector.Length != expected)
            {
                return true;
            }
        }

        return false;
    }

    private async ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> EmbedCore(
        OllamaOptions options,
        IReadOnlyList<string> texts,
        Action<int>? onItemRefused,
        CancellationToken cancellationToken)
    {
        if (options.MaxInputChars is { } maxChars && maxChars < 1)
        {
            return EmbeddingsErrors.Invalid.With("MaxInputChars must be at least 1");
        }

        var prepared = Prepare(texts, options.MaxInputChars);

        var vectors = new List<ReadOnlyMemory<float>>(prepared.Count);
        for (var start = 0; start < prepared.Count; start += BatchSize)
        {
            var batch = await EmbedBatch(options, [.. prepared.Skip(start).Take(BatchSize)], start, onItemRefused, cancellationToken).ConfigureAwait(false);
            if (batch.IsError)
            {
                return batch.Error;
            }

            vectors.AddRange(batch.Value);
        }

        return HasMismatchedDimensions(vectors)
            ? Failed("the embedding server answered vectors of different sizes")
            : vectors;
    }

    private async ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> EmbedBatch(
        OllamaOptions options,
        IReadOnlyList<string> batch,
        int batchStart,
        Action<int>? onItemRefused,
        CancellationToken cancellationToken)
    {
        var reply = await Post(options, batch, cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        if (options.RefusedAsEmpty && IsInputRejected(reply.Value))
        {
            return await EmbedEachRefusing(options, batch, batchStart, onItemRefused, cancellationToken).ConfigureAwait(false);
        }

        if (!options.RefusedAsEmpty && IsContextLength(reply.Value))
        {
            return await EmbedEachHalving(options, batch, cancellationToken).ConfigureAwait(false);
        }

        return Vectors(reply.Value, batch.Count);
    }

    private async ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> EmbedEachRefusing(
        OllamaOptions options,
        IReadOnlyList<string> batch,
        int batchStart,
        Action<int>? onItemRefused,
        CancellationToken cancellationToken)
    {
        var vectors = new List<ReadOnlyMemory<float>>(batch.Count);
        for (var i = 0; i < batch.Count; i++)
        {
            var reply = await Post(options, [batch[i]], cancellationToken).ConfigureAwait(false);
            if (reply.IsError)
            {
                return reply.Error;
            }

            if (IsInputRejected(reply.Value))
            {
                onItemRefused?.Invoke(batchStart + i);
                vectors.Add(ReadOnlyMemory<float>.Empty);
                continue;
            }

            var parsed = Vectors(reply.Value, 1);
            if (parsed.IsError)
            {
                return parsed.Error;
            }

            vectors.Add(parsed.Value[0]);
        }

        return vectors;
    }

    private async ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> EmbedEachHalving(
        OllamaOptions options,
        IReadOnlyList<string> batch,
        CancellationToken cancellationToken)
    {
        // The server does not say which input is too long: send them one at a time, halving the one that is.
        var vectors = new List<ReadOnlyMemory<float>>(batch.Count);
        foreach (var text in batch)
        {
            var one = await EmbedOneHalving(options, text, cancellationToken).ConfigureAwait(false);
            if (one.IsError)
            {
                return one.Error;
            }

            vectors.Add(one.Value);
        }

        return vectors;
    }

    private async ValueTask<Result<ReadOnlyMemory<float>>> EmbedOneHalving(OllamaOptions options, string text, CancellationToken cancellationToken)
    {
        var reply = await Post(options, [text], cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        if (IsContextLength(reply.Value))
        {
            var half = FirstHalf(text);
            if (half.Length == 0)
            {
                return Failed("an input is too long for the embedding model and cannot be cut further");
            }

            reply = await Post(options, [half], cancellationToken).ConfigureAwait(false);
            if (reply.IsError)
            {
                return reply.Error;
            }

            if (IsContextLength(reply.Value))
            {
                return Failed("an input is too long for the embedding model even halved");
            }
        }

        var vectors = Vectors(reply.Value, 1);
        return vectors.IsError ? vectors.Error : vectors.Value[0];
    }

    private ValueTask<Result<Reply>> Post(OllamaOptions options, IReadOnlyList<string> input, CancellationToken cancellationToken)
        => Send(new Uri(new Uri(options.Url), EmbedPath), new EmbedRequest(options.Model, input, options.Truncate), _embedTimeout, cancellationToken);
}
