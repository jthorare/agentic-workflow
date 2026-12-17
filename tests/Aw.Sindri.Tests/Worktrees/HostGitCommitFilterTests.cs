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

    [Fact]
    public async Task A_name_with_a_leading_space_and_a_filter_attribute_is_refused()
    {
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, " lead.bin"), "RAWDATA\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: lead", [" lead.bin"]), Token);

        await AssertRefused(made, " lead.bin");
    }

    [Fact]
    public async Task A_name_that_is_not_UTF8_and_has_a_filter_attribute_is_refused()
    {
        // .NET writes names as UTF-8, so a shell makes the Latin-1 name 'caf\xe9.bin'. A file system that takes only UTF-8 names (APFS) refuses it: nothing to test there.
        var make = ExecutableScript.Write(Path.Combine(_temp.Path, "make-name"), "mkdir -p \"$1/assets\" && printf 'RAWDATA\\n' > \"$1/assets/$(printf 'caf\\351.bin')\"\n");
        using (var made = ExecutableScript.StartWhenNotBusy(new System.Diagnostics.ProcessStartInfo(make, [_repo.Path])))
        {
            await made.WaitForExitAsync(Token);
        }

        Assert.SkipUnless(Directory.Exists(Path.Combine(_repo.Path, "assets")) && Directory.EnumerateFileSystemEntries(Path.Combine(_repo.Path, "assets")).Any(), "this file system takes no name that is not UTF-8");

        try
        {
            var commit = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: assets", ["assets"]), Token);

            await AssertRefused(commit, path: null);
        }
        finally
        {
            // Directory.Delete can't open a name that is not UTF-8, so the shell removes what the shell made.
            var remove = ExecutableScript.Write(Path.Combine(_temp.Path, "remove-name"), "rm -rf \"$1/assets\"\n");
            using var removed = ExecutableScript.StartWhenNotBusy(new System.Diagnostics.ProcessStartInfo(remove, [_repo.Path]));
            await removed.WaitForExitAsync(Token);
        }
    }

    [Fact]
    public async Task Three_thousand_new_files_commit_within_the_budget()
    {
        // The names (about 180 KB) are more than a pipe holds: git check-attr echoes each one, so its output must be read while its input is still being written.
        _ = Directory.CreateDirectory(Path.Combine(_repo.Path, "many"));
        for (var i = 0; i < 3000; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(_repo.Path, "many", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"file-{i:D4}-with-a-name-long-enough-to-fill-the-pipe.md")), "x\n", Token);
        }

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "docs: many", ["many"]), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(3000, (await _repo.Git("show", "--name-only", "--format=", "HEAD")).Split('\n').Length);
    }

    [Fact]
    public async Task A_deleted_file_with_a_filter_attribute_still_commits_its_removal()
    {
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "old.bin"), "POINTER\n", Token);
        string[] quiet = ["-c", "filter.lfs.clean=", "-c", "filter.lfs.required=false", "-c", "user.email=test@example.invalid", "-c", "user.name=test"];
        _ = await _repo.Git([.. quiet, "add", "old.bin"]);
        _ = await _repo.Git([.. quiet, "commit", "-q", "-m", "old"]);
        File.Delete(Path.Combine(_repo.Path, "old.bin"));

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "chore: drop old", ["old.bin"]), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal("D\told.bin", await _repo.Git("show", "--name-status", "--format=", "HEAD"));
        Assert.False(File.Exists(_marker), "the repo's clean filter ran on the host");
    }

    [Fact]
    public async Task A_changed_tracked_file_with_a_filter_attribute_is_refused()
    {
        await CommitQuietly("model.bin", "POINTER\n");
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "model.bin"), "RAWDATA AT LAST\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: model v2", ["model.bin"]), Token);

        await AssertRefused(made, "model.bin");
    }

    [Fact]
    public async Task A_file_already_staged_raw_with_a_filter_attribute_is_refused()
    {
        // Someone else staged the raw blob ('git add' with no 'lfs' driver in reach); the file has not changed since, so only the index against HEAD shows it.
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "staged.bin"), "RAW\n", Token);
        _ = await _repo.Git("-c", "filter.lfs.clean=", "-c", "filter.lfs.required=false", "add", "staged.bin");

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: staged", ["staged.bin"]), Token);

        Assert.True(made.IsError, "the commit went through and stored the raw file");
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
        Assert.Contains("'staged.bin' has the git attribute filter=lfs", made.Error.Message, StringComparison.Ordinal);
        Assert.Equal(_head, await _repo.Git("rev-parse", "HEAD"));
        Assert.False(File.Exists(_marker), "the repo's clean filter ran on the host");
    }

    [Fact]
    public async Task A_gitattributes_in_a_subfolder_is_read()
    {
        _ = Directory.CreateDirectory(Path.Combine(_repo.Path, "data"));
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "data", ".gitattributes"), "*.dat filter=lfs\n", Token);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "data", "set.dat"), "RAWDATA\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: data", ["data"]), Token);

        await AssertRefused(made, "data/set.dat");
    }

    [Fact]
    public async Task A_bare_filter_and_a_symlink_under_a_filter_still_commit()
    {
        // A bare 'filter' names no driver, and git never filters a symlink: git would store each of them as it is, so nothing raw lands.
        _ = Directory.CreateDirectory(Path.Combine(_repo.Path, "odd"));
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "odd", ".gitattributes"), "bare.dat filter\n", Token);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "odd", "bare.dat"), "as is\n", Token);
        _ = File.CreateSymbolicLink(Path.Combine(_repo.Path, "odd", "link.bin"), "bare.dat");

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "chore: odd", ["odd"]), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal("odd/.gitattributes\nodd/bare.dat\nodd/link.bin", await _repo.Git("show", "--name-only", "--format=", "HEAD"));
        Assert.Equal("bare.dat", await _repo.Git("show", "HEAD:odd/link.bin"));
        Assert.False(File.Exists(_marker), "the repo's clean filter ran on the host");
    }

    [Fact]
    public async Task An_empty_filter_with_a_driver_of_the_empty_name_is_refused_and_the_driver_never_runs()
    {
        // git 2.43 runs a '[filter ""]' driver for 'filter=': it is a driver name like any other, so the empty value is refused and the guard empties that driver too.
        await File.AppendAllTextAsync(Path.Combine(_repo.Path, ".git", "config"), $"[filter \"\"]\n\tclean = \"touch '{_marker}'; cat\"\n", Token);
        _ = Directory.CreateDirectory(Path.Combine(_repo.Path, "nameless"));
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "nameless", ".gitattributes"), "* filter=\n", Token);
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, "nameless", "data.dat"), "RAWDATA\n", Token);

        var made = await _commit.Commit(new HostGitCommitRequest(_repo.Path, "feat: nameless", ["nameless"]), Token);

        await AssertRefused(made, path: null);
        Assert.Contains("has the git attribute filter=;", made.Error.Message, StringComparison.Ordinal);
    }

    private async Task CommitQuietly(string name, string text)
    {
        await File.WriteAllTextAsync(Path.Combine(_repo.Path, name), text, Token);
        string[] quiet = ["-c", "filter.lfs.clean=", "-c", "filter.lfs.required=false", "-c", "user.email=test@example.invalid", "-c", "user.name=test"];
        _ = await _repo.Git([.. quiet, "add", name]);
        _ = await _repo.Git([.. quiet, "commit", "-q", "-m", name]);
        _head = await _repo.Git("rev-parse", "HEAD");
    }

    private async Task AssertRefused(Kernel.Result<string> made, string? path)
    {
        Assert.True(made.IsError, "the commit went through and stored the raw file");
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
        if (path is not null)
        {
            Assert.Contains($"'{path}'", made.Error.Message, StringComparison.Ordinal);
        }

        Assert.Contains("filter", made.Error.Message, StringComparison.Ordinal);
        Assert.Equal(_head, await _repo.Git("rev-parse", "HEAD"));
        Assert.Equal(string.Empty, await _repo.Git("diff", "--cached", "--name-only"));
        Assert.False(File.Exists(_marker), "the repo's clean filter ran on the host");
    }
}
