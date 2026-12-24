using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// What the host's commit does with the filter names it reads from the repo's git config (issue 5210): a driver name that 'git -c' can't carry refuses the commit before any git command hashes a
/// file, a config git can't read refuses it too, and a repo that names no filter commits.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class HostGitCommitFilterReadTests : IAsyncLifetime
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
    }

    public ValueTask DisposeAsync()
    {
        _repo.Dispose();
        _temp.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_driver_name_with_an_equals_sign_is_refused_and_never_runs() => await AssertTheNameIsRefusedAndTheDriverNeverRan("a=b");

    [Fact]
    public async Task A_driver_name_that_is_not_utf8_is_refused_and_never_runs() => await AssertTheNameIsRefusedAndTheDriverNeverRan("\u00FFx");

    [Fact]
    public async Task A_config_git_cannot_read_is_refused_and_nothing_is_committed()
    {
        var head = await _repo.Git("rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "a.txt"), "new\n", Token);
        var extra = Path.Combine(_repo.Path, ".git", "extra");
        await File.WriteAllTextAsync(extra, "[bad\n", Token);
        _ = await _repo.Git("config", "--local", "include.path", "extra");

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: new file", ["a.txt"]), Token);

        // Every git command of the repo fails on this config, so the first one, the check of the top level, refuses the commit before the filter names are read.
        Assert.True(made.IsError, "the commit went through with a config git can't read");
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);

        await File.WriteAllTextAsync(extra, string.Empty, Token);
        Assert.Equal(head, await _repo.Git("rev-parse", "HEAD"));
        Assert.Equal(string.Empty, await _repo.Git("diff", "--cached", "--name-only"));
    }

    [Fact]
    public async Task A_repo_that_names_no_filter_commits()
    {
        Assert.Equal(1, (await _repo.Run("config", "--name-only", "--get-regexp", "^filter\\.")).Exit);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "a.txt"), "new\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: new file", ["a.txt"]), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : string.Empty);
        Assert.Equal(await _repo.Git("rev-parse", "HEAD"), made.Value);
        Assert.Equal("a.txt", await _repo.Git("show", "--name-only", "--format=", "HEAD"));
    }

    // The name is written as Latin-1, one byte per char, so '\u00FF' becomes a byte that is never valid in UTF-8.
    private async Task AssertTheNameIsRefusedAndTheDriverNeverRan(string name)
    {
        var file = Path.Combine(_repo.Path, "a.dat");
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, ".gitattributes"), $"*.dat filter={name}\n", Encoding.Latin1, Token);
        await File.WriteAllTextAsync(file, "AAAA\n", Token);
        _ = await _repo.Git("add", ".gitattributes", "a.dat");
        _ = await _repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "data");
        var head = await _repo.Git("rev-parse", "HEAD");
        await File.AppendAllTextAsync(Path.Combine(_repo.Path, ".git", "config"), $"[filter \"{name}\"]\n\tclean = \"touch '{_marker}'; cat\"\n", Encoding.Latin1, Token);

        // Same size, new content, a later modification time: git has to hash the file to learn whether it changed.
        await File.WriteAllTextAsync(file, "BBBB\n", Token);
        File.SetLastWriteTimeUtc(file, File.GetLastWriteTimeUtc(file).AddHours(1));

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: data v2", ["a.dat"]), Token);

        Assert.False(File.Exists(_marker), "the repo's clean filter ran on the host");
        Assert.True(made.IsError, "the commit went through with a driver the host can't turn off");
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
        Assert.Contains("rename the driver", made.Error.Message, StringComparison.Ordinal);
        Assert.Equal(head, await _repo.Git("rev-parse", "HEAD"));

        // The control: the same listing without the host's refusal does run the driver.
        _ = await _repo.Git("ls-files", "--modified", "--", "a.dat");
        Assert.True(File.Exists(_marker), "the driver of this test never runs, so the test proves nothing");
    }
}
