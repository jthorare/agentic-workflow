using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// The host's commit against a real repo whose own config tries to run code: a hook, an fsmonitor and a clean filter all write a marker file when they run, and none may. A symlinked worktree
/// or a path through a symlink is refused (a path with a filter attribute too: HostGitCommitFilterTests). The message reaches git on stdin, so text like '--amend' is only text.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class HostGitCommitTests : IAsyncLifetime
{
    private readonly TempHome _temp = new();
    private readonly HostGitCommit _commit = new(("Test", "test@example.invalid"));
    private TempGitRepo _repo = null!;
    private string _marker = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _repo = await TempGitRepo.Create();
        _ = Directory.CreateDirectory(_temp.Path);
        _marker = Path.Combine(_temp.Path, "ran");
        var hooks = Path.Combine(_repo.Path, ".git", "hooks");
        _ = Directory.CreateDirectory(hooks);
        var hook = Path.Combine(hooks, "pre-commit");
        _ = ExecutableScript.Write(hook, $"touch '{_marker}'\n");
        _ = await _repo.Git("config", "core.hooksPath", hooks);
        _ = await _repo.Git("config", "core.fsmonitor", $"touch '{_marker}'; true");
        _ = await _repo.Git("config", "filter.evil.clean", $"touch '{_marker}'; cat");
        _ = await _repo.Git("config", "filter.evil.required", "true");
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, ".gitattributes"), "*.txt filter=evil\n", Token);
    }

    public ValueTask DisposeAsync()
    {
        _repo.Dispose();
        _temp.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task It_commits_the_named_paths_and_runs_nothing_the_repo_configures()
    {
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "a.md"), "hello\n", Token);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "other.txt"), "left out\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: add a\n\n--amend is only text here", ["a.md"]), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(made.Value, await _repo.Git("rev-parse", "HEAD"));
        Assert.Equal("a.md", await _repo.Git("show", "--name-only", "--format=", "HEAD"));
        Assert.Equal(2, int.Parse(await _repo.Git("rev-list", "--count", "HEAD"), System.Globalization.CultureInfo.InvariantCulture));   // a new commit, not an amended one
        Assert.Contains("--amend is only text here", await _repo.Git("log", "-1", "--format=%B"), StringComparison.Ordinal);
        Assert.False(File.Exists(_marker), "a hook, the fsmonitor or a filter of the repo ran on the host");
    }

    [Fact]
    public async Task A_worktree_reached_through_a_symlink_is_SND_WT_001()
    {
        var link = Path.Combine(_temp.Path, "link");
        _ = Directory.CreateSymbolicLink(link, _repo.Path);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "a.txt"), "x", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(link, "fix", ["a.txt"]), Token);

        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
    }

    [Fact]
    public async Task A_path_through_a_symlinked_folder_is_SND_WT_001()
    {
        var outside = Path.Combine(_temp.Path, "outside");
        _ = Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(Path.Combine(outside, "secret.txt"), "x", Token);
        _ = Directory.CreateSymbolicLink(Path.Combine(_repo.Path, "linked"), outside);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "fix", ["linked/secret.txt"]), Token);

        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
    }

    [Fact]
    public async Task A_folder_that_is_not_a_worktree_top_level_is_SND_WT_001()
    {
        var sub = Path.Combine(_repo.Path, "sub");
        _ = Directory.CreateDirectory(sub);
        await File.WriteAllTextAsync(Path.Combine(sub, "a.txt"), "x", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(sub, "fix", ["a.txt"]), Token);

        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
    }

    [Fact]
    public void Only_a_set_filter_attribute_counts_as_filtered()
    {
        var filtered = HostGitCommit.FilteredPaths("a b.bin\0filter\0lfs\0readme.md\0filter\0unspecified\0plain.bin\0filter\0unset\0c.key\0filter\0set\0").ToList();

        Assert.Equal(new[] { ("a b.bin", "lfs"), ("c.key", "set") }, filtered);
    }

    [Fact]
    public void Every_filter_the_repo_names_is_emptied()
    {
        var guard = HostGitCommit.FilterGuard("filter.evil.clean\nfilter.evil.required\nfilter.lfs.process\n").ToList();

        Assert.Contains("filter.evil.clean=", guard, StringComparer.Ordinal);
        Assert.Contains("filter.evil.smudge=", guard, StringComparer.Ordinal);
        Assert.Contains("filter.lfs.process=", guard, StringComparer.Ordinal);
        Assert.Contains("filter.lfs.required=false", guard, StringComparer.Ordinal);
        Assert.Equal(16, guard.Count);
    }
}
