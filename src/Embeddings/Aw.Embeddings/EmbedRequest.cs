namespace Aw.Embeddings;

/// <summary>The body of POST /api/embed.</summary>
/// <param name="Model">The model name.</param>
/// <param name="Input">The texts.</param>
/// <param name="Truncate">Whether Ollama may truncate over-long inputs; false by default so over-long inputs surface as errors unless opted in.</param>
internal sealed record EmbedRequest(string Model, IReadOnlyList<string> Input, bool Truncate);
