namespace Aw.Sindri.Core.Workshop.Learn;

/// <summary>A path that answered a probe, with the source files that justified that request.</summary>
/// <param name="path">The path on the open server.</param>
/// <param name="state">Whether the files still match.</param>
/// <param name="sourceHashes">SHA-256 in lower-case hex by checkout-relative path.</param>
public sealed class LearnedRouteFact(string path, RouteFactState state, IReadOnlyDictionary<string, string> sourceHashes)
{
    /// <summary>Gets the path on the server.</summary>
    public string Path { get; } = path;

    /// <summary>Gets the current state of the proof.</summary>
    public RouteFactState State { get; } = state;

    /// <summary>Gets the file hashes at probe time.</summary>
    public IReadOnlyDictionary<string, string> SourceHashes { get; } = sourceHashes;
}
