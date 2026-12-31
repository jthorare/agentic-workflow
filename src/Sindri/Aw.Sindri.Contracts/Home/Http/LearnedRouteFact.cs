namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Evidence from a workshop page.</summary>
/// <param name="Path">The page path.</param>
/// <param name="State">The observed state.</param>
/// <param name="SourceHashes">The hashes of the source files.</param>
public sealed record LearnedRouteFact(string Path, string State, IReadOnlyDictionary<string, string> SourceHashes);
