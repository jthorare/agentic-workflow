using System.Text.Json;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;
using Aw.Meta.Core.Worktrees;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>IWorktreeFiles over the file system: the newest file time in the directory and one level below it (directory times and OS metadata files do not count).</summary>
internal sealed class DirectoryWorktreeFiles(Func<string, string?> environment) : IWorktreeFiles
{
    private const int MaxLinks = 40;
    private static readonly Result<string?> _notConfigured = Results.Success<string?>(value: null);

    public async ValueTask<Result<string?>> ConfiguredRoot(string repo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repo);
        if (environment("AW_WORKTREE_ROOT") is { Length: > 0 } fromEnvironment)
        {
            return Results.Success<string?>(fromEnvironment);
        }

        // A missing file, bad JSON or no usable "root" all mean "not configured": the caller falls back to the default.
        try
        {
            var text = await File.ReadAllTextAsync(Path.Combine(repo, ".agentic-workflow", "worktrees.json"), cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(text, options: default);
            var root = document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("root", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            return string.IsNullOrEmpty(root) ? _notConfigured : Results.Success<string?>(root);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return _notConfigured;
        }
    }

    // Walks the path from the root: a segment that is a link is replaced by its target's segments, which are then walked the same way.
    // File.ResolveLinkTarget follows only the last segment, and "/tmp/x" on macOS has its link in the first.
    public string Resolve(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.StartsWith('/'))
        {
            return path;
        }

        try
        {
            return Walk(path) ?? path;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return path;
        }
    }

    // Null when more links are met than a path may hold (40, as the kernel counts): they run in a circle.
    private static string? Walk(string path)
    {
        var left = new Stack<string>(Segments(path));
        List<string> walked = [];
        var links = 0;
        while (left.TryPop(out var segment))
        {
            if (segment == "..")
            {
                walked.RemoveRange(Math.Max(0, walked.Count - 1), Math.Min(1, walked.Count));
                continue;
            }

            walked.Add(segment);
            if (new FileInfo("/" + string.Join('/', walked)).LinkTarget is not { } target)
            {
                continue;
            }

            if (++links > MaxLinks)
            {
                return null;
            }

            walked.RemoveRange(target.StartsWith('/') ? 0 : walked.Count - 1, target.StartsWith('/') ? walked.Count : 1);
            foreach (var next in Segments(target))
            {
                left.Push(next);
            }
        }

        return "/" + string.Join('/', walked);
    }

    // Last segment first, so a stack gives them back in order.
    private static IEnumerable<string> Segments(string path) =>
        path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(static s => s != ".").Reverse();

    // "git worktree lock" writes the reason into <git dir>/locked and never touches the file again, so its time is when the lock was set.
    public ValueTask<DateTimeOffset?> LockSetAt(string gitDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(gitDirectory);
        try
        {
            var file = Path.Combine(gitDirectory, "locked");
            return ValueTask.FromResult<DateTimeOffset?>(File.Exists(file) ? new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero) : null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ValueTask.FromResult<DateTimeOffset?>(null);
        }
    }

    public ValueTask<Result<DateTimeOffset>> NewestChange(string directory, IReadOnlyCollection<string> skipNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(skipNames);
        try
        {
            var newest = DateTime.MinValue;
            foreach (var first in Directory.EnumerateFileSystemEntries(directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Skipped(first, skipNames))
                {
                    continue;
                }

                if (!Directory.Exists(first))
                {
                    newest = Max(newest, File.GetLastWriteTimeUtc(first));
                }
                else if (!File.GetAttributes(first).HasFlag(FileAttributes.ReparsePoint))
                {
                    newest = Max(newest, Children(first, skipNames));
                }
            }

            return ValueTask.FromResult(Results.Success(new DateTimeOffset(newest, TimeSpan.Zero)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult(Results.Failure<DateTimeOffset>(MetaErrors.CommandFailed.With("could not read " + directory + ": " + exception.Message)));
        }
    }

    private static DateTime Children(string directory, IReadOnlyCollection<string> skipNames)
    {
        var newest = DateTime.MinValue;
        foreach (var second in Directory.EnumerateFileSystemEntries(directory))
        {
            if (!Skipped(second, skipNames) && !Directory.Exists(second))
            {
                newest = Max(newest, File.GetLastWriteTimeUtc(second));
            }
        }

        return newest;
    }

    private static bool Skipped(string path, IReadOnlyCollection<string> skipNames) =>
        skipNames.Contains(Path.GetFileName(path), StringComparer.Ordinal) || OsMetadata.IsFileName(Path.GetFileName(path));

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}
