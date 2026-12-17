using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;
using Aw.Meta.Core.Worktrees;

namespace Aw.Meta.Testing;

/// <summary>The in-memory IWorktreeFiles: the one fake, kept honest by WorktreeFilesContract.</summary>
public sealed class InMemoryWorktreeFiles : IWorktreeFiles
{
    private readonly Dictionary<string, Dictionary<string, DateTimeOffset>> _trees = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> _roots = new(StringComparer.Ordinal);

    /// <summary>Sets the worktree root configured for a repo (what the environment or worktrees.json would give).</summary>
    /// <param name="repo">The repo.</param>
    /// <param name="root">The raw root text.</param>
    public void ConfigureRoot(string repo, string root)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(root);
        _roots[repo] = root;
    }

    private readonly Dictionary<string, DateTimeOffset> _locks = new(StringComparer.Ordinal);

    /// <summary>Sets when the lock of the worktree with this git directory was set (the time of its "locked" file).</summary>
    /// <param name="gitDirectory">The worktree's own git directory.</param>
    /// <param name="time">When the lock was set.</param>
    public void SetLock(string gitDirectory, DateTimeOffset time)
    {
        ArgumentNullException.ThrowIfNull(gitDirectory);
        _locks[gitDirectory] = time;
    }

    /// <inheritdoc />
    public ValueTask<DateTimeOffset?> LockSetAt(string gitDirectory, CancellationToken cancellationToken) =>
        ValueTask.FromResult<DateTimeOffset?>(Failure is null && _locks.TryGetValue(gitDirectory, out var time) ? time : null);

    private readonly Dictionary<string, string> _links = new(StringComparer.Ordinal);

    /// <summary>Makes a path a symbolic link to a directory.</summary>
    /// <param name="link">The link's absolute path.</param>
    /// <param name="target">The absolute directory it points to.</param>
    public void Link(string link, string target)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(target);
        _links[link] = target;
    }

    /// <inheritdoc />
    public string Resolve(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var resolved = path;
        for (var followed = 0; followed < MaxLinks && Follow(resolved) is { } next; followed++)
        {
            resolved = next;
        }

        return resolved;
    }

    private const int MaxLinks = 40;

    // The path with its first link replaced by the link's target; null when no part of it is a link.
    private string? Follow(string path)
    {
        foreach (var (link, target) in _links)
        {
            if (string.Equals(path, link, StringComparison.Ordinal) || path.StartsWith(link + "/", StringComparison.Ordinal))
            {
                return target + path[link.Length..];
            }
        }

        return null;
    }

    /// <summary>When set, every call fails with this error.</summary>
    public Error? Failure { get; set; }

    /// <summary>Sets the modification times of a directory's entries (relative path to time; "" is the directory itself).</summary>
    /// <param name="directory">The directory.</param>
    /// <param name="entries">The entries.</param>
    public void Arrange(string directory, IReadOnlyDictionary<string, DateTimeOffset> entries)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(entries);
        _trees[directory] = new Dictionary<string, DateTimeOffset>(entries, StringComparer.Ordinal);
    }

    /// <summary>Sets the time of one file in the directory (a tree with nothing else in it).</summary>
    /// <param name="directory">The directory.</param>
    /// <param name="time">Its modification time.</param>
    public void Touch(string directory, DateTimeOffset time) => Arrange(directory, new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal) { ["touched"] = time });

    /// <inheritdoc />
    public ValueTask<Result<DateTimeOffset>> NewestChange(string directory, IReadOnlyCollection<string> skipNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(skipNames);
        if (Failure is { } error)
        {
            return Done.Failed<DateTimeOffset>(error);
        }

        if (!_trees.TryGetValue(directory, out var entries))
        {
            return Done.Failed<DateTimeOffset>(MetaErrors.CommandFailed.With("no such directory " + directory));
        }

        var newest = entries.Where(e => Counts(e.Key, skipNames) && !IsDirectory(e.Key, entries.Keys)).Select(e => e.Value).DefaultIfEmpty(DateTimeOffset.MinValue).Max();
        return Done.Of(newest);
    }

    /// <inheritdoc />
    public ValueTask<Result<string?>> ConfiguredRoot(string repo, CancellationToken cancellationToken) =>
        Failure is { } error ? Done.Failed<string?>(error) : Done.Of(_roots.TryGetValue(repo, out var root) ? root : null);

    private static bool IsDirectory(string relative, IEnumerable<string> keys) => keys.Any(k => k.StartsWith(relative + "/", StringComparison.Ordinal));

    private static bool Counts(string relative, IReadOnlyCollection<string> skipNames)
    {
        var parts = relative.Length == 0 ? [] : relative.Split('/');
        return parts.Length is > 0 and <= 2 && !parts.Any(part => skipNames.Contains(part, StringComparer.Ordinal) || OsMetadata.IsFileName(part));
    }
}
