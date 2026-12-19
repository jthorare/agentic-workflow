using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Extract;
using Aw.Kernel;

namespace Aw.Context.Tests.GetCode;

/// <summary>A repo reader that counts its single-file reads and its batch reads; with the real reader each one starts a git process.</summary>
internal sealed class CountingRepo(IRepoReader inner, Func<IReadOnlyList<string>, bool>? failBatch = null) : IRepoReader
{
    private int _singles;
    private int _batches;

    /// <summary>Calls of <see cref="Read"/>: one file each.</summary>
    internal int Singles => Volatile.Read(ref _singles);

    /// <summary>Calls of <see cref="ReadBatch"/>, whatever each one held.</summary>
    internal int Batches => Volatile.Read(ref _batches);

    public ValueTask<Result<string>> Head(ContextRepo repo, CancellationToken cancellationToken) => inner.Head(repo, cancellationToken);

    public ValueTask<Result<IReadOnlyList<string>>> ListFiles(ContextRepo repo, string commit, CancellationToken cancellationToken) => inner.ListFiles(repo, commit, cancellationToken);

    public ValueTask<Result<string>> Read(ContextRepo repo, string commit, string path, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _singles);
        return inner.Read(repo, commit, path, cancellationToken);
    }

    public ValueTask<Result<IReadOnlyList<RepoFile>>> ReadBatch(ContextRepo repo, string commit, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _batches);
        return failBatch is not null && failBatch(paths)
            ? ValueTask.FromResult<Result<IReadOnlyList<RepoFile>>>(ContextErrors.ExtractionUnreadable.With("the batch is down"))
            : inner.ReadBatch(repo, commit, paths, cancellationToken);
    }

    public ValueTask<Result<IReadOnlyDictionary<string, string>>> BlobIds(ContextRepo repo, string commit, IReadOnlyList<string> paths, CancellationToken cancellationToken) => inner.BlobIds(repo, commit, paths, cancellationToken);

    public ValueTask<Result<RepoChanges>> Changes(ContextRepo repo, DiffRange range, CancellationToken cancellationToken) => inner.Changes(repo, range, cancellationToken);
}
