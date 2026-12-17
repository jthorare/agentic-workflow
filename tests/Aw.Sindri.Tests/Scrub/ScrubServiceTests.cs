using Aw.Sindri.Features.Scrub;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>'sindri scrub' (cutover spec §6.2 items 1 and 4): stdin redaction through Aw.Redaction, the staged scan, and the hook installer, against a real throwaway git repo.</summary>
public sealed class ScrubServiceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Stdin_comes_back_redacted_and_the_secret_is_gone()
    {
        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Stdin, Text: $"key = {ScrubFixtures.Secret}\nplain\n"), Token);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
        Assert.DoesNotContain(ScrubFixtures.Secret, done.Value.Output, StringComparison.Ordinal);
        Assert.Contains("[REDACTED:", done.Value.Output, StringComparison.Ordinal);
        Assert.Contains("plain", done.Value.Output, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_refuses_an_added_secret_with_SND_SCRUB_002()
    {
        using var repo = await TempGitRepo.Create();
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "f.txt"), $"k = \"{ScrubFixtures.Secret}\"\n", Token);
        _ = await repo.Git("add", "f.txt");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.Equal("SND-SCRUB-002", done.Error.Code);
        Assert.Contains("f.txt:1", done.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ScrubFixtures.Secret, done.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_reads_added_lines_only_so_removing_a_committed_secret_passes()
    {
        using var repo = await TempGitRepo.Create();
        var file = Path.Combine(repo.Path, "f.txt");
        await File.WriteAllTextAsync(file, $"k = \"{ScrubFixtures.Secret}\"\n", Token);
        _ = await repo.Git("add", "f.txt");
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", "secret");
        await File.WriteAllTextAsync(file, "k = \"gone\"\n", Token);
        _ = await repo.Git("add", "f.txt");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_outside_a_repo_is_SND_SCRUB_004()
    {
        using var home = new TempHome();

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: home.Path), Token);

        Assert.Equal("SND-SCRUB-004", done.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_with_a_git_diff_that_fails_is_SND_SCRUB_005()
    {
        using var repo = await TempGitRepo.Create();
        await File.WriteAllTextAsync(Path.Combine(repo.Path, ".git", "index"), "not an index", Token);

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.Equal("SND-SCRUB-005", done.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_during_a_merge_ignores_secrets_already_present_in_MERGE_HEAD()
    {
        using var repo = await CreateMergeRepo();
        await CommitFile(repo, "shared.txt", "line1\nline2\nline3\n", "base");
        _ = await repo.Git("checkout", "-q", "-b", "other");
        await CommitFile(repo, "imported.txt", $"k = \"{ScrubFixtures.Secret}\"\n", "imported secret");
        await CommitFile(repo, "shared.txt", $"line1\nline2\nline3\nk = \"{ScrubFixtures.Secret}\"\n", "shifted secret");
        _ = await repo.Git("checkout", "-q", "main");
        await CommitFile(repo, "shared.txt", "head-top\nline1\nline2\nline3\n", "head top");
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "merge", "--no-commit", "--no-ff", "other");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_during_a_merge_refuses_secrets_introduced_in_conflict_resolution_or_a_new_file()
    {
        using var repo = await CreateMergeRepo();
        await CommitFile(repo, "conflict.txt", "val = \"base\"\n", "base");
        _ = await repo.Git("checkout", "-q", "-b", "other");
        await CommitFile(repo, "from-other.txt", $"k = \"{ScrubFixtures.Secret}\"\n", "other secret");
        await CommitFile(repo, "conflict.txt", "val = \"other\"\n", "other edit");
        _ = await repo.Git("checkout", "-q", "main");
        await CommitFile(repo, "conflict.txt", "val = \"main\"\n", "main edit");
        var (exit, _, _) = await repo.Run("merge", "--no-commit", "--no-ff", "other");
        Assert.Equal(1, exit);

        await File.WriteAllTextAsync(Path.Combine(repo.Path, "conflict.txt"), $"val = \"{ScrubFixtures.Secret}\"\n", Token);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "added.txt"), $"k = \"{ScrubFixtures.Secret}\"\n", Token);
        _ = await repo.Git("add", "conflict.txt", "added.txt");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.Equal("SND-SCRUB-002", done.Error.Code);
        Assert.Contains("conflict.txt:1", done.Error.Message, StringComparison.Ordinal);
        Assert.Contains("added.txt:1", done.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("from-other.txt", done.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_during_an_octopus_merge_ignores_secrets_from_any_parent_and_catches_new_ones()
    {
        using var repo = await CreateMergeRepo();
        _ = await repo.Git("checkout", "-q", "-b", "p2");
        await CommitFile(repo, "p2.txt", $"k = \"{ScrubFixtures.Secret}\"\n", "p2 secret");
        _ = await repo.Git("checkout", "-q", "main");
        _ = await repo.Git("checkout", "-q", "-b", "p3");
        await CommitFile(repo, "p3.txt", $"k = \"{ScrubFixtures.Secret}\"\n", "p3 secret");
        _ = await repo.Git("checkout", "-q", "main");
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "merge", "--no-commit", "p2", "p3");

        var clean = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);
        Assert.True(clean.IsSuccess, clean.IsError ? clean.Error.Message : null);

        await File.WriteAllTextAsync(Path.Combine(repo.Path, "new.txt"), $"k = \"{ScrubFixtures.Secret}\"\n", Token);
        _ = await repo.Git("add", "new.txt");

        var caught = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);
        Assert.Equal("SND-SCRUB-002", caught.Error.Code);
        Assert.Contains("new.txt:1", caught.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("p2.txt", caught.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("p3.txt", caught.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("0000000000000000000000000000000000000000")]
    [InlineData("--no-patch")]
    public async Task Staged_with_a_corrupt_MERGE_HEAD_fails_closed_with_SND_SCRUB_005(string entry)
    {
        using var repo = await TempGitRepo.Create();
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "f.txt"), "hello\n", Token);
        _ = await repo.Git("add", "f.txt");
        var mergeHead = await repo.Git("rev-parse", "--path-format=absolute", "--git-path", "MERGE_HEAD");
        await File.WriteAllTextAsync(mergeHead, entry + "\n", Token);

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.Equal("SND-SCRUB-005", done.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_during_a_merge_in_a_linked_worktree_resolves_its_own_MERGE_HEAD()
    {
        using var repo = await CreateMergeRepo();
        _ = await repo.Git("checkout", "-q", "-b", "other");
        await CommitFile(repo, "imported.txt", $"k = \"{ScrubFixtures.Secret}\"\n", "other secret");
        _ = await repo.Git("checkout", "-q", "main");
        using var worktreeParent = new TempHome();
        var worktree = Path.Combine(worktreeParent.Path, "wt");
        _ = await repo.Git("worktree", "add", "-q", "-b", "wt-branch", worktree, "main");
        await TempGitRepo.GitIn(worktree, "-c", "user.email=t@example.invalid", "-c", "user.name=t", "merge", "--no-commit", "--no-ff", "other");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: worktree), Token);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
    }

    private static async Task<TempGitRepo> CreateMergeRepo()
    {
        // Git needs a committer even for merge --no-commit. A linked worktree shares this repo's local config.
        var repo = await TempGitRepo.Create();
        _ = await repo.Git("config", "--local", "user.email", "t@example.invalid");
        _ = await repo.Git("config", "--local", "user.name", "t");
        return repo;
    }

    private static async Task CommitFile(TempGitRepo repo, string name, string content, string message)
    {
        await File.WriteAllTextAsync(Path.Combine(repo.Path, name), content, Token);
        _ = await repo.Git("add", name);
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", message);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Install_writes_the_v3_hook_where_git_says_with_the_given_bin_and_marks_it_executable()
    {
        using var repo = await TempGitRepo.Create();
        var expected = await repo.Git("rev-parse", "--path-format=absolute", "--git-path", "hooks/pre-commit");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.InstallPreCommit, Repo: repo.Path, Bin: "/stable/sindri"), Token);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
        Assert.Equal(expected, done.Value.HookPath);
        var text = await File.ReadAllTextAsync(expected, Token);
        Assert.Contains("# sindri-pre-commit v3", text, StringComparison.Ordinal);
        Assert.Contains("SINDRI='/stable/sindri'", text, StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(File.GetUnixFileMode(expected).HasFlag(UnixFileMode.UserExecute));
        }
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(ScrubFixtures.V2Hook)]
    [InlineData(ScrubFixtures.V1Hook)]
    public async Task Install_replaces_a_v2_or_v1_hook(string old)
    {
        using var repo = await TempGitRepo.Create();
        var hook = await repo.Git("rev-parse", "--path-format=absolute", "--git-path", "hooks/pre-commit");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        await File.WriteAllTextAsync(hook, old, Token);

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.InstallPreCommit, Repo: repo.Path, Bin: "/stable/sindri"), Token);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
        var text = await File.ReadAllTextAsync(hook, Token);
        Assert.Contains("# sindri-pre-commit v3", text, StringComparison.Ordinal);
        Assert.DoesNotContain("shape", text, StringComparison.Ordinal);
        Assert.DoesNotContain("/old/sindri", text, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(ScrubFixtures.ForeignHook)]
    [InlineData(ScrubFixtures.MentionsMarker)]
    public async Task Install_refuses_a_foreign_hook_with_SND_SCRUB_003_and_leaves_it_alone(string foreign)
    {
        using var repo = await TempGitRepo.Create();
        var hook = await repo.Git("rev-parse", "--path-format=absolute", "--git-path", "hooks/pre-commit");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        await File.WriteAllTextAsync(hook, foreign, Token);

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.InstallPreCommit, Repo: repo.Path, Bin: "/stable/sindri"), Token);

        Assert.Equal("SND-SCRUB-003", done.Error.Code);
        Assert.Equal(foreign, await File.ReadAllTextAsync(hook, Token));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Install_respects_core_hooksPath_by_writing_nothing_there_and_refusing_with_SND_SCRUB_003()
    {
        using var repo = await TempGitRepo.Create();
        var shared = Path.Combine(repo.Path, "shared-hooks");
        _ = await repo.Git("config", "core.hooksPath", shared);

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.InstallPreCommit, Repo: repo.Path, Bin: "/stable/sindri"), Token);

        Assert.Equal("SND-SCRUB-003", done.Error.Code);
        Assert.False(Directory.Exists(shared));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Install_outside_a_repo_is_SND_SCRUB_004()
    {
        using var home = new TempHome();

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.InstallPreCommit, Repo: home.Path, Bin: "/stable/sindri"), Token);

        Assert.Equal("SND-SCRUB-004", done.Error.Code);
    }
}
