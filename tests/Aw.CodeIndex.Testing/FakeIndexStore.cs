using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Planning;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Testing;

/// <summary>
/// The index files in memory (spec §11). Stub level: a publish swaps the live index whole, a build works on a copy, a
/// disposed unpublished build leaves the live index alone, and <see cref="Damage"/> makes a repo's index read as damaged.
/// CI-3 adds IndexStoreContract, which this fake and the SQLite store both pass.
/// </summary>
public sealed class FakeIndexStore : IIndexStore
{
    private readonly Dictionary<RepoName, FakeIndexData> _live = [];
    private readonly HashSet<RepoName> _damaged = [];
    private readonly Dictionary<RepoName, Interrupted> _interrupted = [];
    private readonly Dictionary<RepoName, Dictionary<(string Model, string Hash), ReadOnlyMemory<float>>> _staged = [];
    private readonly HashSet<RepoName> _staging = [];

    /// <summary>Makes the repo's index read as damaged (SND-CODEIDX-010) until a build publishes a new one.</summary>
    /// <param name="repo">The repo.</param>
    public void Damage(RepoName repo) => _ = _damaged.Add(repo);

    /// <inheritdoc />
    public ValueTask<Result<IndexHeader?>> ReadHeader(RepoName repo, CancellationToken cancellationToken)
        => ValueTask.FromResult(
            _damaged.Contains(repo) ? Fail<IndexHeader?>()
            : _live.TryGetValue(repo, out var data) ? (Result<IndexHeader?>)data.Header
            : (Result<IndexHeader?>)(IndexHeader?)null);

    /// <inheritdoc />
    public ValueTask<Result<IIndexReader>> OpenRead(RepoName repo, CancellationToken cancellationToken)
        => ValueTask.FromResult(
            _damaged.Contains(repo) ? Fail<IIndexReader>()
            : _live.TryGetValue(repo, out var data) ? (Result<IIndexReader>)new FakeIndexReader(data.Copy())
            : CodeIndexErrors.IndexNotBuilt.With("no index for this repo yet"));

    /// <inheritdoc />
    public ValueTask<Result<IIndexBuild>> BeginBuild(RepoName repo, bool incremental, CancellationToken cancellationToken)
    {
        var from = incremental && !_damaged.Contains(repo) && _live.TryGetValue(repo, out var live) ? live : null;
        var data = from?.Copy() ?? new FakeIndexData();
        return ValueTask.FromResult<Result<IIndexBuild>>(new FakeIndexBuild(data, from?.Header, from is not null, published => Swap(repo, published)));
    }

    /// <inheritdoc />
    public ValueTask<Result<IIndexBuild>> ResumeOrBegin(RepoName repo, string stamp, CancellationToken cancellationToken)
    {
        var live = _damaged.Contains(repo) ? null : _live.GetValueOrDefault(repo);
        var left = TakeInterrupted(repo, stamp, live);
        var resumed = left is not null;
        var build = left ?? Interruptible(live, stamp);
        return ValueTask.FromResult<Result<IIndexBuild>>(new FakeIndexBuild(build.Data, resumed ? null : live?.Header, !resumed && live is not null, published => Swap(repo, published))
        {
            Resumed = resumed,
            OnKeep = () => _interrupted[repo] = build,
        });
    }

    /// <inheritdoc />
    public ValueTask<Result<IVectorStage>> OpenVectorStage(RepoName repo, CancellationToken cancellationToken)
    {
        if (!_staging.Add(repo))
        {
            return ValueTask.FromResult<Result<IVectorStage>>(CodeIndexErrors.IndexBusy.With("another run has the staged vectors"));
        }

        if (!_staged.TryGetValue(repo, out var kept))
        {
            _staged[repo] = kept = [];
        }

        return ValueTask.FromResult<Result<IVectorStage>>(new FakeVectorStage(kept, () => _staging.Remove(repo)));
    }

    private Interrupted? TakeInterrupted(RepoName repo, string stamp, FakeIndexData? live)
        => _interrupted.Remove(repo, out var left)
            && string.Equals(left.Stamp, stamp, StringComparison.Ordinal)
            && (left.CopiedFrom is null || ReferenceEquals(left.CopiedFrom, live))
            ? left
            : null;

    // As the SQLite store: when every file is read again, the copied ones lose their blob until they are, and the index they came from does not matter.
    private static Interrupted Interruptible(FakeIndexData? live, string stamp)
    {
        var data = live?.Copy() ?? new FakeIndexData();
        if (BuildPlanner.StructureHolds(live?.Header?.Layers ?? [], stamp))
        {
            return new Interrupted(data, stamp, live);
        }

        foreach (var file in data.Files.Values.ToList())
        {
            data.Files[file.Path] = file with { Blob = string.Empty };
        }

        return new Interrupted(data, stamp, CopiedFrom: null);
    }

    private void Swap(RepoName repo, FakeIndexData published)
    {
        _live[repo] = published;
        _ = _damaged.Remove(repo);
    }

    private sealed record Interrupted(FakeIndexData Data, string Stamp, FakeIndexData? CopiedFrom);

    /// <inheritdoc />
    public ValueTask<Result<Unit>> Sweep(RepoName repo, CancellationToken cancellationToken)
        => ValueTask.FromResult<Result<Unit>>(Unit.Value);

    private static Result<T> Fail<T>() => CodeIndexErrors.IndexDamaged.With("the index file is damaged");
}
