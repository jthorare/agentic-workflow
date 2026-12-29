using Aw.CodeIndex.Core.Model;
using Aw.Kernel;

namespace Aw.CodeIndex.Core.Ports;

/// <summary>
/// The vectors an embed run has made that no published index holds yet (issue 6335). They are kept by the hash of the text they were made from, never by symbol, so a
/// build that comes in between can't make one wrong: a changed text has another hash. An implementation must keep what <see cref="Add"/> returned success for over a stop or a
/// crash, start empty when what it kept is damaged, and give a repo's stage to one run at a time. Disposing an empty stage leaves no vectors file behind.
/// </summary>
public interface IVectorStage : IAsyncDisposable
{
    /// <summary>The kept vectors of the given texts.</summary>
    /// <param name="model">Only vectors of this model count (<see cref="IEmbedder.IdentityFor"/>).</param>
    /// <param name="hashes">The hashes of the texts (<see cref="Embedding.EmbedText.HashOf"/>).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The vectors by hash; a text without one is not in it. An empty vector marks a text the model refused.</returns>
    public ValueTask<Result<IReadOnlyDictionary<string, ReadOnlyMemory<float>>>> Find(string model, IReadOnlyList<string> hashes, CancellationToken cancellationToken);

    /// <summary>Keeps vectors, all of them or none; one of the same model and text replaces the old one.</summary>
    /// <param name="vectors">The vectors.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Add(IReadOnlyList<StagedVector> vectors, CancellationToken cancellationToken);

    /// <summary>Drops every kept vector: a published index holds them now.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Clear(CancellationToken cancellationToken);
}
