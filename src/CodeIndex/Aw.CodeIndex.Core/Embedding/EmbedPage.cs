using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;

namespace Aw.CodeIndex.Core.Embedding;

/// <summary>One page of an embed run: the symbols to embed and where their vectors go.</summary>
/// <param name="Settings">The embeddings settings.</param>
/// <param name="Stage">Keeps the vectors until the run publishes them.</param>
/// <param name="Candidates">The symbols.</param>
/// <param name="Before">How far the layer was before this page: the count the progress lines go on from.</param>
/// <param name="Progress">Told a counts-only line per request to the model.</param>
public sealed record EmbedPage(EmbeddingsSettings Settings, IVectorStage Stage, IReadOnlyList<EmbedCandidate> Candidates, EmbeddingProgress Before, IProgress<string> Progress);
