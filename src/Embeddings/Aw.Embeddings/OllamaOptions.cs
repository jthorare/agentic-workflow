namespace Aw.Embeddings;

/// <summary>Where the embedder talks and which model it must find there.</summary>
/// <param name="Url">The server, an http URL on 127.0.0.1 or [::1] ('localhost' is refused).</param>
/// <param name="Model">The model name as Ollama lists it ('nomic-embed-text:latest'); never a cloud model.</param>
/// <param name="Digest">The pinned manifest digest, 'sha256:' and 64 hex digits (the prefix is optional), or null when any installed digest for the model is accepted.</param>
public sealed record OllamaOptions(string Url, string Model, string? Digest)
{
    /// <summary>Gets a value indicating whether requests set Ollama's 'truncate' flag; false by default so over-long inputs are surfaced rather than silently cut.</summary>
    public bool Truncate { get; init; }

    /// <summary>Gets an optional maximum character length applied before sending each input (surrogate-pair safe); null leaves inputs untouched.</summary>
    public int? MaxInputChars { get; init; }

    /// <summary>Gets a value indicating whether inputs rejected by the server (HTTP 400, 413, or 422) are retried individually and returned as empty vectors instead of failing the batch.</summary>
    public bool RefusedAsEmpty { get; init; }
}
