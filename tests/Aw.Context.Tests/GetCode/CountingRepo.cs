using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Extract;
using Aw.Kernel;

namespace Aw.Context.Tests.GetCode;

/// <summary>A repo reader that counts its single-file reads and its batch reads; with the real reader each one starts a git process.</summary>
internal sealed class CountingRepo(IRepoReader inner, Func<IReadOnlyList<string>, bool>? failBatch = null, Func<int, CancellationToken, Task>? onSingle = null) : IRepoReader
{
    private int _singles;
    private int _batches;
    private long _largestAnswer;

    /// <summary>Calls of <see cref="Read"/>: one file each.</summary>
    internal int Singles => Volatile.Read(ref _singles);

    /// <summary>Calls of <see cref="ReadBatch"/>, whatever each one held.</summary>
    internal int Batches => Volatile.Read(ref _batches);

    /// <summary>The most characters one answer of the batch read held at once.</summary>
    internal long LargestAnswer => Volatile.Read(ref _largestAnswer);

    public ValueTask<Result<string>> Head(ContextRepo repo, CancellationToken cancellationToken) => inner.Head(repo, cancellationToken);

    public ValueTask<Result<IReadOnlyList<string>>> ListFiles(ContextRepo repo, string commit, CancellationToken cancellationToken) => inner.ListFiles(repo, commit, cancellationToken);

    public async ValueTask<Result<string>> Read(ContextRepo repo, string commit, string path, CancellationToken cancellationToken)
    {
        var call = Interlocked.Increment(ref _singles);
        if (onSingle is not null)
        {
            await onSingle(call, cancellationToken);
        }

        return await inner.Read(repo, commit, path, cancellationToken);
    }

    public async ValueTask<Result<IReadOnlyList<RepoFile>>> ReadBatch(ContextRepo repo, string commit, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _batches);
        if (failBatch is not null && failBatch(paths))
        {
            return ContextErrors.ExtractionUnreadable.With("the batch is down");
        }

        var answer = await inner.ReadBatch(repo, commit, paths, cancellationToken);
        _largestAnswer = Math.Max(_largestAnswer, answer.IsError ? 0 : answer.Value.Sum(f => (long)f.Text.Length));
        return answer;
    }

    public ValueTask<Result<IReadOnlyDictionary<string, string>>> BlobIds(ContextRepo repo, string commit, IReadOnlyList<string> paths, CancellationToken cancellationToken) => inner.BlobIds(repo, commit, paths, cancellationToken);

    public ValueTask<Result<RepoChanges>> Changes(ContextRepo repo, DiffRange range, CancellationToken cancellationToken) => inner.Changes(repo, range, cancellationToken);
}
