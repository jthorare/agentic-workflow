using Aw.Meta.Core.Ports;
using Xunit;

namespace Aw.Meta.Testing;

/// <summary>The IWorktreeFiles contract: the same tests run against the in-memory fake and the real file-system adapter.</summary>
public abstract class WorktreeFilesContract
{
    private static readonly DateTimeOffset _old = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] _skip = ["bin", ".git"];

    /// <summary>The adapter under test.</summary>
    /// <returns>The adapter.</returns>
    protected abstract IWorktreeFiles Create();

    /// <summary>A fresh directory holding the entries given (paths relative to it, a trailing slash for a directory; "" is the directory itself), each with the given modification time.</summary>
    /// <param name="entries">Relative path to time.</param>
    /// <returns>The directory.</returns>
    protected abstract string Arrange(IReadOnlyDictionary<string, DateTimeOffset> entries);

    /// <summary>A repo with the worktree root set the ways the owner can: in worktrees.json, in the environment, both or neither.</summary>
    /// <param name="fileRoot">The "root" the repo's .agentic-workflow/worktrees.json holds; null means no file.</param>
    /// <param name="environmentRoot">The AW_WORKTREE_ROOT value the adapter will see; null means unset.</param>
    /// <returns>The repo directory.</returns>
    protected abstract string ArrangeRoot(string? fileRoot, string? environmentRoot);

    /// <summary>A worktree's git directory, with a "locked" file of the given time in it, or with none.</summary>
    /// <param name="lockedAt">The lock file's modification time; null means no lock file.</param>
    /// <returns>The git directory.</returns>
    protected abstract string ArrangeLock(DateTimeOffset? lockedAt);

    /// <summary>A directory "lane" whose parent can also be reached through a symbolic link.</summary>
    /// <returns>The directory spelled through the link, and spelled without it.</returns>
    protected abstract (string ThroughLink, string Direct) ArrangeLinkedParent();

    /// <summary>A link in the middle of a path is followed, so both spellings of one directory resolve to the same text (#5353).</summary>
    [Fact]
    public void Both_spellings_of_a_directory_under_a_linked_parent_resolve_to_one_path()
    {
        var (throughLink, direct) = ArrangeLinkedParent();
        var files = Create();

        var resolved = files.Resolve(throughLink);

        Expect.That(resolved == files.Resolve(direct), "one directory, one path: " + resolved);
        Expect.That(resolved != throughLink, "the link's own spelling is gone");
        Expect.That(files.Resolve(resolved) == resolved, "a physical path stays as it is");
    }

    /// <summary>A path under a link that does not exist on disk still has its link followed.</summary>
    [Fact]
    public void A_missing_directory_under_a_linked_parent_resolves_through_the_link()
    {
        var (throughLink, direct) = ArrangeLinkedParent();
        var files = Create();

        Expect.That(files.Resolve(throughLink + "-gone") == files.Resolve(direct + "-gone"), "the missing tail is kept");
    }

    /// <summary>The lock file's modification time is when the lock was set.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_time_of_the_lock_file_is_when_the_lock_was_set()
    {
        var gitDirectory = ArrangeLock(_old.AddHours(5));

        var at = await Create().LockSetAt(gitDirectory, CancellationToken.None);

        Expect.That(at == _old.AddHours(5), "the lock file's time is returned");
    }

    /// <summary>No lock file gives null, not an error.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_git_directory_with_no_lock_file_has_no_lock_time()
    {
        var gitDirectory = ArrangeLock(lockedAt: null);

        var at = await Create().LockSetAt(gitDirectory, CancellationToken.None);

        Expect.That(at is null, "no lock file reads as null");
    }

    /// <summary>A git directory that does not exist gives null, not an error.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_git_directory_that_does_not_exist_has_no_lock_time()
    {
        var at = await Create().LockSetAt("/no/such/git-dir-for-aw-meta", CancellationToken.None);

        Expect.That(at is null, "a missing directory reads as null");
    }

    /// <summary>Nothing set gives null, not an error.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task No_configured_root_is_null()
    {
        var repo = ArrangeRoot(fileRoot: null, environmentRoot: null);

        var result = await Create().ConfiguredRoot(repo, CancellationToken.None);

        Expect.That(result.IsSuccess && result.Value is null, "nothing set reads as null");
    }

    /// <summary>The file's root comes back as written.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_root_in_the_file_is_returned()
    {
        var repo = ArrangeRoot(fileRoot: "~/trees/app", environmentRoot: null);

        var result = await Create().ConfiguredRoot(repo, CancellationToken.None);

        Expect.That(result.IsSuccess && result.Value == "~/trees/app", "the file's root is returned");
    }

    /// <summary>The environment beats the file.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_environment_wins_over_the_file()
    {
        var repo = ArrangeRoot(fileRoot: "/from/file", environmentRoot: "/from/env");

        var result = await Create().ConfiguredRoot(repo, CancellationToken.None);

        Expect.That(result.IsSuccess && result.Value == "/from/env", "AW_WORKTREE_ROOT wins");
    }

    /// <summary>The newest time of the directory and its first two levels wins.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_newest_of_the_directory_and_its_top_two_levels_is_returned()
    {
        var newer = _old.AddDays(3);
        var directory = Arrange(new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal) { [string.Empty] = _old, ["src/"] = _old, ["src/a.cs"] = newer, ["README.md"] = _old.AddDays(1) });

        var result = await Create().NewestChange(directory, _skip, CancellationToken.None);

        Expect.That(result.IsSuccess, "it reads");
        Expect.That(result.Value == newer, "the level-two file's time wins");
    }

    /// <summary>Build output and git's own directory are left out, with what is under them.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Skipped_names_and_what_is_under_them_do_not_count()
    {
        var directory = Arrange(new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal) { [string.Empty] = _old, ["bin/"] = _old.AddDays(9), ["bin/x.dll"] = _old.AddDays(9), ["a.txt"] = _old.AddDays(1) });

        var result = await Create().NewestChange(directory, _skip, CancellationToken.None);

        Expect.That(result.IsSuccess && result.Value == _old.AddDays(1), "only the non-skipped entries count");
    }

    /// <summary>A directory's own time does not count, only files' times (#4515: a .DS_Store write bumps its folder).</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_directorys_own_time_does_not_count()
    {
        var directory = Arrange(new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal) { [string.Empty] = _old.AddDays(9), ["src/"] = _old.AddDays(8), ["src/a.cs"] = _old, ["b.txt"] = _old.AddDays(1) });

        var result = await Create().NewestChange(directory, _skip, CancellationToken.None);

        Expect.That(result.IsSuccess && result.Value == _old.AddDays(1), "only file times count");
    }

    /// <summary>OS metadata files do not count, at either level.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_ds_store_file_does_not_count_at_either_level()
    {
        var directory = Arrange(new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal) { [".DS_Store"] = _old.AddDays(9), ["src/"] = _old, ["src/.DS_Store"] = _old.AddDays(9), ["src/a.cs"] = _old.AddDays(1) });

        var result = await Create().NewestChange(directory, _skip, CancellationToken.None);

        Expect.That(result.IsSuccess && result.Value == _old.AddDays(1), ".DS_Store is left out");
    }

    /// <summary>A directory that cannot be read is an error, so the caller keeps the worktree.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_directory_that_does_not_exist_is_an_error()
    {
        var result = await Create().NewestChange("/no/such/dir-for-aw-meta", _skip, CancellationToken.None);

        Expect.That(result.IsError, "a missing directory fails");
    }
}
