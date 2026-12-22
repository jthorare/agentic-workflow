using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// The host's commit in a repo whose filter driver is not in '.git/config' itself (issue 5210): in a file '.git/config' includes ('include.path', 'includeIf'), or in '.git/config.worktree'
/// under 'extensions.worktreeConfig'. git reads all three for the repo, so the host commit must empty those drivers too. Each test changes a tracked file at the same size with a newer
/// modification time: 'git ls-files --modified' then has to hash the file, and hashing runs the driver's clean command unless it was emptied. The commit is refused (SND-WT-001) and the
/// clean command does not run.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class HostGitCommitIncludedFilterTests : IAsyncLifetime
{
    private readonly TempHome _temp = new();
    private readonly HostGitCommit _commit = new(("Test", "test@example.invalid"));
    private TempGitRepo _repo = null!;
    private string _marker = null!;
    private string _head = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Driver => $"[filter \"x\"]\n\tclean = \"touch '{_marker}'; cat\"\n";

    public async ValueTask InitializeAsync()
    {
        _repo = await TempGitRepo.Create();
        _ = Directory.CreateDirectory(_temp.Path);
        _marker = Path.Combine(_temp.Path, "ran");

        // 'a.dat' is committed before any config names the 'x' driver, so the commit stores it as it is and runs nothing.
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, ".gitattributes"), "*.dat filter=x\n", Token);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "a.dat"), "AAAA\n", Token);
        _ = await _repo.Git("add", ".gitattributes", "a.dat");
        _ = await _repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "data");
        _head = await _repo.Git("rev-parse", "HEAD");
    }

    public ValueTask DisposeAsync()
    {
        _repo.Dispose();
        _temp.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_driver_in_the_repos_own_config_never_runs()
    {
        // The control: the place the host commit already reads.
        await File.AppendAllTextAsync(Path.Combine(_repo.Path, ".git", "config"), Driver, Token);

        await AssertRefusedAndTheDriverNeverRan();
    }

    [Fact]
    public async Task A_driver_in_a_file_named_by_include_path_never_runs()
    {
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, ".git", "extra"), Driver, Token);
        _ = await _repo.Git("config", "--local", "include.path", "extra");

        await AssertRefusedAndTheDriverNeverRan();
    }

    [Fact]
    public async Task A_driver_in_a_file_named_by_includeIf_never_runs()
    {
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, ".git", "extra"), Driver, Token);
        _ = await _repo.Git("config", "--local", "includeIf.onbranch:main.path", "extra");

        await AssertRefusedAndTheDriverNeverRan();
    }

    [Fact]
    public async Task A_driver_in_config_worktree_never_runs()
    {
        _ = await _repo.Git("config", "--local", "extensions.worktreeConfig", "true");
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, ".git", "config.worktree"), Driver, Token);

        await AssertRefusedAndTheDriverNeverRan();
    }

    private async Task AssertRefusedAndTheDriverNeverRan()
    {
        Assert.Contains("filter.x.clean", await _repo.Git("config", "--includes", "--name-only", "--get-regexp", "^filter\\."), StringComparison.Ordinal);

        // Same size, new content, a later modification time: the index can't tell from the file's stat alone, so git hashes the file to learn whether it changed.
        var file = Path.Combine(_repo.Path, "a.dat");
        await File.WriteAllTextAsync(file, "BBBB\n", Token);
        File.SetLastWriteTimeUtc(file, File.GetLastWriteTimeUtc(file).AddHours(1));

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: data v2", ["a.dat"]), Token);

        Assert.False(File.Exists(_marker), "the repo's clean filter ran on the host");
        Assert.True(made.IsError, "the commit went through and stored the raw file");
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
        Assert.Contains("'a.dat' has the git attribute filter=x", made.Error.Message, StringComparison.Ordinal);
        Assert.Equal(_head, await _repo.Git("rev-parse", "HEAD"));
        Assert.Equal(string.Empty, await _repo.Git("-c", "filter.x.clean=", "diff", "--cached", "--name-only"));
    }
}
