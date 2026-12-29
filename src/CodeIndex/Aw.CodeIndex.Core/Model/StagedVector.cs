namespace Aw.CodeIndex.Core.Model;

/// <summary>A vector an embed run made that no published index holds yet.</summary>
/// <param name="TextHash">The hash of the text it was made from (<see cref="Embedding.EmbedText.HashOf"/>).</param>
/// <param name="Model">The model that made it (<see cref="Ports.IEmbedder.IdentityFor"/>).</param>
/// <param name="Vector">The vector; empty when the model refused the text.</param>
public sealed record StagedVector(string TextHash, string Model, ReadOnlyMemory<float> Vector);
