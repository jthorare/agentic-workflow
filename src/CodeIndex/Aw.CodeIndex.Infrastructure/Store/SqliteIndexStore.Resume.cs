using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;

namespace Aw.CodeIndex.Infrastructure.Store;

internal sealed partial class SqliteIndexStore
{
    public ValueTask<Result<IIndexBuild>> ResumeOrBegin(RepoName repo, string stamp, CancellationToken cancellationToken)
        => Locked(repo, async hold => await Resume(repo, stamp, hold, cancellationToken).ConfigureAwait(false) ?? await StartInterruptible(repo, stamp, hold, cancellationToken).ConfigureAwait(false), cancellationToken);

    /// <summary>The interrupted build, or null when there is none to go on with; one that can't be gone on with is deleted.</summary>
    private async Task<Result<SqliteIndexBuild>?> Resume(RepoName repo, string stamp, IAsyncDisposable hold, CancellationToken cancellationToken)
    {
        if (_files.InterruptedBuild(repo) is not { } ulid)
        {
            return null;
        }

        var path = _files.DbPath(repo, ulid);
        if (await OpenInterrupted(repo, path, stamp, cancellationToken).ConfigureAwait(false) is { } connection)
        {
            _files.RecordBuild(repo, ulid);
            return new SqliteIndexBuild(new BuildTarget(_files, repo, ulid, hold), connection, previous: null, resumed: true);
        }

        IndexFiles.DeleteWithSidecars(path);
        _files.ClearInterruptible(repo, ulid);
        return null;
    }

    private async Task<SqliteConnection?> OpenInterrupted(RepoName repo, string path, string stamp, CancellationToken cancellationToken)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.LinkTarget is not null)
        {
            return null;
        }

        var opened = await new SqliteConnectionFactory(new SqliteOptions(path)).Open(cancellationToken).ConfigureAwait(false);
        if (opened.IsError)
        {
            return null;
        }

        var resumes = false;
        try
        {
            resumes = await SqliteIndexBuild.CanResume(opened.Value, stamp, _files.LiveUlid(repo), cancellationToken).ConfigureAwait(false);
            return resumes ? opened.Value : null;
        }
        catch (SqliteException)
        {
            return null;   // damaged, or not an index: the build starts over
        }
        finally
        {
            if (!resumes)
            {
                await opened.Value.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task<Result<SqliteIndexBuild>> StartInterruptible(RepoName repo, string stamp, IAsyncDisposable hold, CancellationToken cancellationToken)
    {
        var started = await StartBuild(repo, incremental: true, hold, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return started;
        }

        var marked = false;
        try
        {
            var mark = await started.Value.MarkInterruptible(stamp, cancellationToken).ConfigureAwait(false);
            marked = mark.IsSuccess;
            return mark.IsError ? mark.Error : started;
        }
        finally
        {
            if (!marked)
            {
                await started.Value.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
