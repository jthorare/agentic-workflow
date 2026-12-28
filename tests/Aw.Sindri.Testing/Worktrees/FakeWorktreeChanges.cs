using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Testing.Worktrees;

/// <summary>An <see cref="IWorktreeChanges"/> in memory: the stamp and the changed files a test gave for a folder. A folder it was not given has no stamp; one set to fail answers an error.</summary>
public sealed class FakeWorktreeChanges : IWorktreeChanges
{
    private readonly Dictionary<string, string> _stamps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<string>> _files = new(StringComparer.Ordinal);
    private readonly List<string> _reads = [];
    private readonly HashSet<string> _failing = new(StringComparer.Ordinal);

    /// <summary>How many stamps were asked for, over every folder.</summary>
    public int Fingerprints { get; private set; }

    /// <summary>The folders whose files were read, one entry per read.</summary>
    public IReadOnlyList<string> Reads => _reads;

    /// <summary>Holds the stamp and files of a folder.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="stamp">Its stamp; change it to say the tree moved.</param>
    /// <param name="files">The files it changed.</param>
    /// <returns>The same instance.</returns>
    public FakeWorktreeChanges With(string path, string stamp, params string[] files)
    {
        _stamps[path] = stamp;
        _files[path] = [.. files];
        return this;
    }

    /// <summary>Makes the file read of a folder fail with an error.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <returns>The same instance.</returns>
    public FakeWorktreeChanges Failing(string path)
    {
        _ = _failing.Add(path);
        return this;
    }

    /// <inheritdoc/>
    public ValueTask<string?> Fingerprint(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Fingerprints++;
        return ValueTask.FromResult(_stamps.GetValueOrDefault(path));
    }

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<string>>> Changed(string path, string baseCommit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _reads.Add(path);
        return ValueTask.FromResult(_failing.Contains(path) || !_files.TryGetValue(path, out var files)
            ? SindriErrors.WorktreeGitFailed.With($"git failed in {path}")
            : Results.Success(files));
    }
}
