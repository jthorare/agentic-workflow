using System.Text.Json;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;
using Aw.Meta.Core.Worktrees;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>IWorktreeFiles over the file system: the newest file time in the directory and one level below it (directory times and OS metadata files do not count).</summary>
internal sealed class DirectoryWorktreeFiles(Func<string, string?> environment) : IWorktreeFiles
{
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

    public string Resolve(string path) => path;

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
