using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// The host's commit in a repo that uses a clean filter (Git LFS, git-crypt): '*.bin filter=lfs' in .gitattributes. The host never runs a filter, so a commit of such a path would store the raw
/// file where every other commit holds the filtered form (issue 5035). It is refused with SND-WT-001 naming the path: HEAD does not move, nothing is staged and the filter does not run.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class HostGitCommitFilterTests : IAsyncLifetime
{
    private readonly TempHome _temp = new();
    private readonly HostGitCommit _commit = new(("Test", "test@example.invalid"));
    private TempGitRepo _repo = null!;
    private string _marker = null!;
    private string _head = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _repo = await TempGitRepo.Create();
        _ = Directory.CreateDirectory(_temp.Path);
        _marker = Path.Combine(_temp.Path, "ran");
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, ".gitattributes"), "*.bin filter=lfs\n*.key filter=git-crypt diff=git-crypt\nplain.bin -filter\n", Token);
        _ = await _repo.Git("add", ".gitattributes");
        _ = await _repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "attributes");

        // The 'lfs' driver is in the repo's own config, as 'git lfs install --local' writes it; 'git-crypt' is in no config the host commit reads, as a driver of the owner's global config.
        _ = await _repo.Git("config", "filter.lfs.clean", $"touch '{_marker}'; echo POINTER");
        _ = await _repo.Git("config", "filter.lfs.required", "true");
        _head = await _repo.Git("rev-parse", "HEAD");
    }

    public ValueTask DisposeAsync()
    {
        _repo.Dispose();
        _temp.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_file_with_a_filter_attribute_is_SND_WT_001_and_nothing_is_committed()
    {
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "model.bin"), "RAWDATA\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: new model", ["model.bin"]), Token);

        await AssertRefused(made, "model.bin");
    }

    [Fact]
    public async Task A_folder_that_holds_a_file_with_a_filter_attribute_is_SND_WT_001()
    {
        _ = Directory.CreateDirectory(Path.Combine(_repo.Path, "assets"));
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "assets", "notes.md"), "notes\n", Token);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "assets", "model.bin"), "RAWDATA\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: assets", ["assets"]), Token);

        await AssertRefused(made, "assets/model.bin");
    }

    [Fact]
    public async Task A_filter_no_config_of_the_repo_names_is_refused_too()
    {
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "prod.key"), "PLAINTEXT SECRET\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "chore: key", ["prod.key"]), Token);

        await AssertRefused(made, "prod.key");
    }

    [Fact]
    public async Task Paths_with_no_filter_or_with_the_filter_unset_still_commit()
    {
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "readme.md"), "hello\n", Token);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "plain.bin"), "RAW ON PURPOSE\n", Token);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "model.bin"), "left out\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "docs: readme", ["readme.md", "plain.bin"]), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(made.Value, await _repo.Git("rev-parse", "HEAD"));
        Assert.Equal("plain.bin\nreadme.md", await _repo.Git("show", "--name-only", "--format=", "HEAD"));
        Assert.Equal("RAW ON PURPOSE", await _repo.Git("show", "HEAD:plain.bin"));
        Assert.False(File.Exists(_marker), "the repo's clean filter ran on the host");
    }

    private async Task AssertRefused(Aw.Kernel.Result<string> made, string path)
    {
        Assert.True(made.IsError, "the commit went through and stored the raw file");
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
        Assert.Contains($"'{path}'", made.Error.Message, StringComparison.Ordinal);
        Assert.Contains("filter", made.Error.Message, StringComparison.Ordinal);
        Assert.Equal(_head, await _repo.Git("rev-parse", "HEAD"));
        Assert.Equal(string.Empty, await _repo.Git("diff", "--cached", "--name-only"));
        Assert.False(File.Exists(_marker), "the repo's clean filter ran on the host");
    }
}
