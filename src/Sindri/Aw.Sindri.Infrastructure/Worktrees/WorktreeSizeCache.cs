using System.Collections.Concurrent;
using System.Threading.Channels;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// The worktree sizes in memory (issue 5042). <see cref="Read"/> answers from a dictionary and queues the folder when it has no size or the size is older than <see cref="Fresh"/>;
/// <see cref="MeasureNext"/> takes one queued folder and walks it on the thread pool. A folder is queued at most once at a time, so 100 worktrees of several GB cost one walk each
/// per <see cref="Fresh"/>, one after the other, and a list never waits for any of them. Nothing is stored on disk: a restart measures again.
/// </summary>
/// <param name="clock">The time of a measure.</param>
/// <param name="measure">Walks a folder and sums its files; null for the real walk (<see cref="Walk"/>).</param>
internal sealed class WorktreeSizeCache(TimeProvider clock, Func<string, CancellationToken, long?>? measure = null) : IWorktreeSizes
{
    /// <summary>How long a measured size is served before the folder is measured again.</summary>
    internal static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

    private static readonly EnumerationOptions _everyFile = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };   // why: the default skips hidden files, and '.git' and every dot file is hidden on Unix; a link is never followed, so a tree is counted once

    private readonly ConcurrentDictionary<string, Measured> _sizes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _queued = new(StringComparer.Ordinal);
    private readonly Channel<string> _wanted = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Func<string, CancellationToken, long?> _measure = measure ?? Walk;

    private sealed record Measured(long? Bytes, DateTimeOffset At);

    public long? Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var known = _sizes.TryGetValue(path, out var size);
        if ((!known || clock.GetUtcNow() - size!.At >= Fresh) && _queued.TryAdd(path, value: true))
        {
            _ = _wanted.Writer.TryWrite(path);
        }

        return known ? size!.Bytes : null;
    }

    public async ValueTask MeasureNext(CancellationToken cancellationToken)
    {
        var path = await _wanted.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var bytes = await Task.Run(() => _measure(path, cancellationToken), cancellationToken).ConfigureAwait(false);
            _sizes[path] = new Measured(bytes, clock.GetUtcNow());
        }
        finally
        {
            _ = _queued.TryRemove(path, out _);
        }
    }

    /// <summary>The bytes of every file under <paramref name="path"/> (the files' lengths, links not followed).</summary>
    /// <param name="path">The folder.</param>
    /// <param name="cancellationToken">Stops the walk.</param>
    /// <returns>The sum; null when the folder is gone or the walk could not finish.</returns>
    internal static long? Walk(string path, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(path))
        {
            return null;
        }

        try
        {
            var total = 0L;
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", _everyFile))
            {
                cancellationToken.ThrowIfCancellationRequested();
                total += Length(file);
            }

            return total;
        }
        catch (IOException)   // the folder went away under the walk
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    // a file removed between the listing and the read counts as nothing
    private static long Length(FileInfo file)
    {
        try
        {
            return file.Length;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
