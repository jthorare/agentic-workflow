using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Context.Http;

namespace Aw.Sindri.Contracts.Memory.Http;

/// <summary>A fact as an answer shows it: never the embedding.</summary>
/// <param name="Key">The fact's key (on the wire: 'id').</param>
/// <param name="Text">The scrubbed text.</param>
/// <param name="Tags">The tags.</param>
/// <param name="Provenance">Where it came from.</param>
/// <param name="ExpiresAt">When it expires, or null.</param>
/// <param name="RefreshedAt">When it was last written.</param>
/// <param name="Score">The recall score; null outside a search.</param>
public sealed record MemoryFactView(
    [property: JsonPropertyName("id")] string Key,
    string Text,
    IReadOnlyList<string> Tags,
    MemoryProvenance Provenance,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset RefreshedAt,
    float? Score)
{
    /// <inheritdoc />
    public override string ToString() => "MemoryFactView(hidden)";
}
