using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;

namespace Aw.CodeIndex.Infrastructure.Store;

/// <summary>
/// The per-repo index files as SQLite databases (spec §4.1): one immutable file per published build and a pointer file
/// that is the only thing ever replaced, so a reader sees the old index or the new one and a killed build leaves the live
/// index alone.
/// </summary>
internal sealed partial class SqliteIndexStore(string directory, TimeProvider time, IRepoIndexLock locks) : IIndexStore
{
    private readonly IndexFiles _files = new(directory);

    /// <summary>For tests: runs when the file of a new build is there and before the live index is copied into it.</summary>
    internal Func<ValueTask> BuildFileCreated { get; set; } = static () => ValueTask.CompletedTask;

    /// <summary>For tests: runs with the path of a new build file when the live index has just been copied into it.</summary>
    internal Action<string> BuildFileCopied { get; set; } = static _ => { };

    /// <summary>For tests: runs with the bytes read when a new build file was read ahead of its use.</summary>
    internal Action<long> BuildFileRead { get; set; } = static _ => { };

    /// <summary>For tests: runs before a build checks the whole live file.</summary>
    internal Action Checking { get; set; } = static () => { };

    /// <summary>For tests: see <see cref="IndexFiles.PointerRead"/>.</summary>
    internal Func<ValueTask> PointerRead { set => _files.PointerRead = value; }

    /// <summary>For tests: see <see cref="IndexFiles.LiveRead"/>.</summary>
    internal Action<string>? LiveRead { set => _files.LiveRead = value; }

    public async ValueTask<Result<IndexHeader?>> ReadHeader(RepoName repo, CancellationToken cancellationToken)
    {
        var opened = await Open(repo, "Reading the index header", cancellationToken).ConfigureAwait(false);
        if (opened.IsError)
        {
            return opened.Error;
        }

        if (opened.Value is not { } reader)
        {
            return (IndexHeader?)null;
        }

        await using (reader.ConfigureAwait(false))
        {
            return reader.Header;
        }
    }

    public async ValueTask<Result<IIndexReader>> OpenRead(RepoName repo, CancellationToken cancellationToken)
    {
        var opened = await Open(repo, "Opening the index", cancellationToken).ConfigureAwait(false);
        if (opened.IsError)
        {
            return opened.Error;
        }

        return opened.Value is { } reader
            ? reader
            : CodeIndexErrors.IndexNotBuilt.With($"There is no index for '{repo.Value}' yet.");
    }

    // A build holds the repo's index lock from the copy of the live index to its dispose, so the publish of an embed run and a build never
    // interleave and neither publishes over the other's work; the build releases it, and a build that fails to start releases it here.
    public ValueTask<Result<IIndexBuild>> BeginBuild(RepoName repo, bool incremental, CancellationToken cancellationToken)
        => Locked(repo, async hold => await StartBuild(repo, incremental, hold, cancellationToken).ConfigureAwait(false), cancellationToken);

    private async ValueTask<Result<IIndexBuild>> Locked(RepoName repo, Func<IAsyncDisposable, ValueTask<Result<SqliteIndexBuild>>> start, CancellationToken cancellationToken)
    {
        var hold = await locks.Take(repo, CodeIndexRules.IndexLockWait, cancellationToken).ConfigureAwait(false);
        if (hold.IsError)
        {
            return hold.Error;
        }

        var handedOver = false;
        try
        {
            var begun = await SqliteFailure.Guard("Starting a build", () => start(hold.Value)).ConfigureAwait(false);
            if (begun.IsError)
            {
                return begun.Error;
            }

            handedOver = true;
            return begun.Value;
        }
        finally
        {
            if (!handedOver)
            {
                await hold.Value.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    public ValueTask<Result<Unit>> Sweep(RepoName repo, CancellationToken cancellationToken)
    {
        _files.Sweep(repo, time.GetUtcNow());
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    private async ValueTask<Result<SqliteIndexReader?>> Open(RepoName repo, string what, CancellationToken cancellationToken)
    {
        var live = await _files.LeaseLive(repo).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        if (live.Value is not { } file)
        {
            return (SqliteIndexReader?)null;
        }

        var reader = await SqliteFailure.Guard(what, async () => await SqliteIndexReader.Open(file.Path, file.Lease, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        return reader.IsError ? reader.Error : reader.Value;
    }

    private async ValueTask<Result<SqliteIndexBuild>> StartBuild(RepoName repo, bool incremental, IAsyncDisposable hold, CancellationToken cancellationToken)
    {
        _files.EnsureDirectory();
        var previous = incremental ? await UsableLive(repo, cancellationToken).ConfigureAwait(false) : null;
        var ulid = Ulid.New(time);
        var path = _files.DbPath(repo, ulid);
        _files.RecordBuild(repo, ulid);
        IAsyncDisposable? lease = null;
        var started = false;
        try
        {
            // Before the file is there: a sweep never sees a build's file that nobody holds.
            lease = IndexFiles.Lease(path);
            await CreateBuildFile(previous?.Path, path, cancellationToken).ConfigureAwait(false);
            var connection = await new SqliteConnectionFactory(new SqliteOptions(path)).Open(cancellationToken).ConfigureAwait(false);
            if (connection.IsError)
            {
                return connection.Error;
            }

            // Nobody goes on with this file after a crash, so its journal can stay in memory: a write-ahead log would write every row twice (issue 6335).
            // MarkInterruptible takes the log back for a build that can be gone on with.
            _ = await Sql.Scalar(connection.Value, "PRAGMA journal_mode = MEMORY", cancellationToken).ConfigureAwait(false);
            if (previous is null)
            {
                await IndexSchema.Create(connection.Value, cancellationToken).ConfigureAwait(false);
            }

            started = true;
            return new SqliteIndexBuild(new BuildTarget(_files, repo, ulid, hold, lease), connection.Value, previous?.Header);
        }
        finally
        {
            if (!started)
            {
                await Discard(repo, ulid, lease).ConfigureAwait(false);
            }
        }
    }

    // What a build that never started leaves behind.
    private async ValueTask Discard(RepoName repo, string ulid, IAsyncDisposable? lease)
    {
        if (lease is not null)
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }

        IndexFiles.DeleteWithSidecars(_files.DbPath(repo, ulid));
        _files.ClearBuild(repo, ulid);
    }

    /// <summary>The live index, when it can be copied: it opens, has this schema and passes a quick integrity check. Anything else starts the build over.</summary>
    private async Task<LiveIndex?> UsableLive(RepoName repo, CancellationToken cancellationToken)
    {
        var live = _files.LivePath(repo);
        if (live.IsError || live.Value is not { } path)
        {
            return null;
        }

        try
        {
            var opened = await SqliteIndexReader.Open(path, lease: null, cancellationToken).ConfigureAwait(false);
            if (opened.IsError)
            {
                return null;
            }

            var reader = opened.Value;
            await using (reader.ConfigureAwait(false))
            {
                return _files.TakePublished(path) || await Check(reader, cancellationToken).ConfigureAwait(false) ? new LiveIndex(path, reader.Header) : null;
            }
        }
        catch (Exception exception) when (exception is SqliteException or InvalidDataException)
        {
            return null;
        }
    }

    private async Task<bool> Check(SqliteIndexReader reader, CancellationToken cancellationToken)
    {
        Checking();
        return await reader.QuickCheck(cancellationToken).ConfigureAwait(false);
    }

    // The copy is the file system's own: where it can (APFS, Btrfs, XFS) it shares the blocks of the live file, so a batch of an embed run writes what
    // it changes and not the whole index (issue 6335). Elsewhere it is a plain copy. Either way the new file is private and as new as this build.
    // It is read once from start to end: a file that shares blocks is not in the page cache, and SQLite would fetch it from disk page by page.
    private async Task CreateBuildFile(string? copyFrom, string path, CancellationToken cancellationToken)
    {
        await IndexFiles.CreatePrivate(path).DisposeAsync().ConfigureAwait(false);
        await BuildFileCreated().ConfigureAwait(false);
        if (copyFrom is null)
        {
            return;
        }

        await Task.Run(() => File.Copy(copyFrom, path, overwrite: true), cancellationToken).ConfigureAwait(false);
        BuildFileCopied(path);
        IndexFiles.MakePrivate(path);
        File.SetLastWriteTimeUtc(path, time.GetUtcNow().UtcDateTime);
        BuildFileRead(await ReadAhead(path, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<long> ReadAhead(string path, CancellationToken cancellationToken)
    {
        var copy = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, bufferSize: 1 << 20, FileOptions.SequentialScan | FileOptions.Asynchronous);
        await using (copy.ConfigureAwait(false))
        {
            await copy.CopyToAsync(Stream.Null, cancellationToken).ConfigureAwait(false);
            return copy.Position;
        }
    }

    private sealed record LiveIndex(string Path, IndexHeader Header);
}
