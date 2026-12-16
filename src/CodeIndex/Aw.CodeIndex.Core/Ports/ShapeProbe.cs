namespace Aw.CodeIndex.Core.Ports;

/// <summary>A symbol that is not in the index, asked about by its shape: the duplicate check's question to a reader.</summary>
/// <param name="ShapeHash">Its shape hash; the reader's exact matches carry the same one.</param>
/// <param name="MinHash">Its MinHash, or empty under <see cref="CodeIndexRules.MinCloneTokens"/> tokens.</param>
/// <param name="BandKeys">Its LSH band keys; empty with an empty MinHash.</param>
/// <param name="MinTokens">The fewest tokens an exact match may have.</param>
public sealed record ShapeProbe(string ShapeHash, ReadOnlyMemory<byte> MinHash, IReadOnlyList<string> BandKeys, int MinTokens);
