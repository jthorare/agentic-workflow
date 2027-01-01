using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Testing;
using Aw.Kernel;

namespace Aw.CodeIndex.Tests.Build;

/// <summary>The fake embedder with a step before each request, told the request's number from 1: where a build, a stop or time passing falls inside an embed run.</summary>
internal sealed class HookedEmbedder(FakeEmbedder inner, Func<int, Task> before, string? identity = null) : IEmbedder
{
    private int _requests;

    public string ModelFor(EmbeddingsSettings settings) => inner.ModelFor(settings);

    public string IdentityFor(EmbeddingsSettings settings) => identity ?? inner.IdentityFor(settings);

    public ValueTask<Result<Unit>> Probe(EmbeddingsSettings settings, CancellationToken cancellationToken) => inner.Probe(settings, cancellationToken);

    public async ValueTask<Result<IReadOnlyList<ReadOnlyMemory<float>>>> Embed(EmbeddingsSettings settings, IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        await before(++_requests);
        cancellationToken.ThrowIfCancellationRequested();
        return await inner.Embed(settings, texts, cancellationToken);
    }
}
