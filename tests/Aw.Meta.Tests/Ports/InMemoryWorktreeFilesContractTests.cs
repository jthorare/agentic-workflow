using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Ports;

/// <summary>The in-memory worktree files pass the same contract as the real adapter.</summary>
[Lane(TestLane.Unit)]
public sealed class InMemoryWorktreeFilesContractTests : WorktreeFilesContract
{
    private readonly InMemoryWorktreeFiles _fake = new();
    private int _directories;

    protected override IWorktreeFiles Create() => _fake;

    protected override string ArrangeRoot(string? fileRoot, string? environmentRoot)
    {
        var repo = "/fake/repo-" + (++_directories).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if ((environmentRoot ?? fileRoot) is { } configured)
        {
            _fake.ConfigureRoot(repo, configured);
        }

        return repo;
    }

    protected override string ArrangeLock(DateTimeOffset? lockedAt)
    {
        var gitDirectory = "/fake/repo/.git/worktrees/tree-" + (++_directories).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (lockedAt is { } at)
        {
            _fake.SetLock(gitDirectory, at);
        }

        return gitDirectory;
    }

    protected override (string ThroughLink, string Direct) ArrangeLinkedParent()
    {
        _fake.Link("/fake/short", "/fake/real/trees");
        return ("/fake/short/lane", "/fake/real/trees/lane");
    }

    protected override string Arrange(IReadOnlyDictionary<string, DateTimeOffset> entries)
    {
        var directory = "/fake/tree-" + (++_directories).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _fake.Arrange(directory, entries.ToDictionary(e => e.Key.TrimEnd('/'), e => e.Value, StringComparer.Ordinal));
        return directory;
    }
}
