using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Testing;

/// <summary>An <see cref="IRepoDiff"/> holding a base commit on the default branch and a head commit on a branch off it.</summary>
/// <param name="Diff">The implementation.</param>
/// <param name="Path">The checkout the refs are read in.</param>
/// <param name="Base">The base commit (the default branch's tip).</param>
/// <param name="Head">The head commit (HEAD).</param>
/// <param name="Cleanup">Deletes what the arrangement made, or null.</param>
public sealed record ArrangedDiff(IRepoDiff Diff, string Path, CommitSha Base, CommitSha Head, IDisposable? Cleanup) : IDisposable
{
    /// <inheritdoc />
    public void Dispose() => Cleanup?.Dispose();
}
