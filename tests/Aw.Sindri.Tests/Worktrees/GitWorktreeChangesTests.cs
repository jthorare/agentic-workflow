using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The collision radar's git reads (#5511 PR 4) against a real temp repo: the committed diff against the base, the working tree on top of it, and a stamp that moves with a commit.</summary>
[Lane(TestLane.Integration)]
public sealed class GitWorktreeChangesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Changed_joins_the_diff_against_the_base_with_modified_and_untracked_files()
    {
        using var repo = await TempGitRepo.Create(2);
        var start = (await repo.Git("rev-parse", "HEAD~1")).Trim();
        var committed = (await repo.Git("diff", "--name-only", "HEAD~1", "HEAD")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        _ = Directory.CreateDirectory(Path.Combine(repo.Path, "infra", "prod"));
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "infra", "prod", "main.tf"), "x", Ct);

        var changed = await new GitWorktreeChanges().Changed(repo.Path, start, Ct);

        Assert.True(changed.IsSuccess, changed.IsError ? changed.Error.Message : null);
        Assert.Equal([.. committed.Append("infra/prod/main.tf").Order(StringComparer.Ordinal)], changed.Value);
    }

    [Fact]
    public async Task Changed_fails_for_a_base_git_does_not_know()
    {
        using var repo = await TempGitRepo.Create();

        var changed = await new GitWorktreeChanges().Changed(repo.Path, new string('a', 40), Ct);

        Assert.True(changed.IsError);
    }

    [Fact]
    public async Task The_stamp_moves_with_a_commit_and_a_folder_git_cannot_read_has_none()
    {
        using var repo = await TempGitRepo.Create();
        var changes = new GitWorktreeChanges();
        var before = await changes.Fingerprint(repo.Path, Ct);

        await TempGitRepo.GitIn(repo.Path, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "more");

        Assert.NotNull(before);
        Assert.NotEqual(before, await changes.Fingerprint(repo.Path, Ct), StringComparer.Ordinal);
        Assert.Null(await changes.Fingerprint(Path.Combine(Path.GetTempPath(), "aw-no-such-" + Path.GetRandomFileName()), Ct));
    }

    [Fact]
    public async Task A_tree_that_did_not_move_keeps_its_stamp_without_asking_git()
    {
        using var repo = await TempGitRepo.Create();
        var changes = new GitWorktreeChanges();
        var before = await changes.Fingerprint(repo.Path, Ct);

        Directory.Delete(Path.Combine(repo.Path, ".git", "objects"), recursive: true);   // git no longer takes the folder for a repository, so an answer can only be the remembered one

        Assert.NotNull(before);
        Assert.Equal(before, await changes.Fingerprint(repo.Path, Ct));
        Assert.Null(await new GitWorktreeChanges().Fingerprint(repo.Path, Ct));
    }

    [Fact]
    public async Task The_stamp_of_a_linked_tree_moves_with_a_commit_a_staged_file_and_packed_refs()
    {
        using var repo = await TempGitRepo.Create();
        var tree = Path.Combine(repo.Path, "linked");
        _ = await repo.Git("worktree", "add", "-q", "-b", "feat", tree);
        var changes = new GitWorktreeChanges();
        var first = await changes.Fingerprint(tree, Ct);
        await TempGitRepo.GitIn(tree, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "more");
        var committed = await changes.Fingerprint(tree, Ct);
        _ = await repo.Git("pack-refs", "--all");
        var packed = await changes.Fingerprint(tree, Ct);
        await File.WriteAllTextAsync(Path.Combine(tree, "new.txt"), "x", Ct);
        await TempGitRepo.GitIn(tree, "add", "new.txt");
        var staged = await changes.Fingerprint(tree, Ct);

        Assert.NotNull(first);
        Assert.NotEqual(first, committed, StringComparer.Ordinal);
        Assert.Equal(committed!.Split(':')[0], packed!.Split(':')[0]);
        Assert.NotEqual(packed, staged, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("refs/heads/main", false)]
    [InlineData("refs/heads/main", true)]   // the branch is in packed-refs only
    [InlineData("HEAD", false)]   // detached
    public async Task The_stamp_moves_when_only_what_HEAD_points_at_does(string moved, bool packed)
    {
        using var repo = await TempGitRepo.Create(2);
        var (first, last) = ((await repo.Git("rev-parse", "HEAD~1")).Trim(), (await repo.Git("rev-parse", "HEAD")).Trim());
        _ = moved == "HEAD" ? await repo.Git("checkout", "-q", "--detach") : packed ? await repo.Git("pack-refs", "--all") : string.Empty;
        var changes = new GitWorktreeChanges();
        var before = await changes.Fingerprint(repo.Path, Ct);

        _ = await repo.Git("update-ref", "--no-deref", moved, first);   // no index, no file and no folder moves

        Assert.StartsWith(last, before, StringComparison.Ordinal);
        Assert.StartsWith(first, await changes.Fingerprint(repo.Path, Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task After_a_merge_of_main_only_the_branchs_own_files_are_listed()
    {
        using var repo = await TempGitRepo.Create();
        string[] who = ["-c", "user.email=test@example.invalid", "-c", "user.name=test"];
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "seed.txt"), "s", Ct);
        _ = await repo.Git(["add", "-A"]);
        _ = await repo.Git([.. who, "commit", "-q", "-m", "seed"]);
        var start = (await repo.Git("rev-parse", "HEAD")).Trim();
        _ = await repo.Git("checkout", "-q", "-b", "feat");
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "b.cs"), "b", Ct);
        _ = await repo.Git(["add", "-A"]);
        _ = await repo.Git([.. who, "commit", "-q", "-m", "branch work"]);
        _ = await repo.Git("checkout", "-q", "main");
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "main.tf"), "m", Ct);
        _ = await repo.Git(["add", "-A"]);
        _ = await repo.Git([.. who, "commit", "-q", "-m", "main moves"]);
        _ = await repo.Git("update-ref", "refs/remotes/origin/main", "main");
        _ = await repo.Git("symbolic-ref", "refs/remotes/origin/HEAD", "refs/remotes/origin/main");
        _ = await repo.Git("checkout", "-q", "feat");
        _ = await repo.Git([.. who, "merge", "-q", "--no-edit", "main"]);

        var changed = await new GitWorktreeChanges().Changed(repo.Path, start, Ct);

        Assert.Equal(["b.cs"], changed.Value);
    }

    [Fact]
    public async Task The_stamp_moves_when_a_file_is_created_in_the_root()
    {
        using var repo = await TempGitRepo.Create();
        var changes = new GitWorktreeChanges();
        var before = await changes.Fingerprint(repo.Path, Ct);
        await Task.Delay(50, Ct);

        await File.WriteAllTextAsync(Path.Combine(repo.Path, "new.tf"), "x", Ct);

        Assert.NotEqual(before, await changes.Fingerprint(repo.Path, Ct), StringComparer.Ordinal);
    }

    // The lag the scanner covers with its MaxAge: an edit inside a nested, already tracked file moves neither HEAD, the root folder nor the index.
    [Fact]
    public async Task The_stamp_does_not_move_for_a_nested_edit_of_a_tracked_file()
    {
        using var repo = await TempGitRepo.Create();
        _ = Directory.CreateDirectory(Path.Combine(repo.Path, "sub"));
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "sub", "a.tf"), "1", Ct);
        _ = await repo.Git("add", "-A");
        await TempGitRepo.GitIn(repo.Path, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "a");
        var changes = new GitWorktreeChanges();
        var before = await changes.Fingerprint(repo.Path, Ct);
        await Task.Delay(50, Ct);

        await File.WriteAllTextAsync(Path.Combine(repo.Path, "sub", "a.tf"), "2", Ct);

        Assert.Equal(before, await changes.Fingerprint(repo.Path, Ct), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_stamp_moves_when_a_file_is_staged()
    {
        using var repo = await TempGitRepo.Create();
        _ = Directory.CreateDirectory(Path.Combine(repo.Path, "sub"));
        var changes = new GitWorktreeChanges();
        var before = await changes.Fingerprint(repo.Path, Ct);
        await Task.Delay(50, Ct);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "sub", "n.tf"), "1", Ct);

        _ = await repo.Git("add", "-A");

        Assert.NotEqual(before, await changes.Fingerprint(repo.Path, Ct), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Reading_a_tree_with_a_stale_index_does_not_move_its_stamp()
    {
        using var repo = await TempGitRepo.Create();
        var file = Path.Combine(repo.Path, "a.tf");
        await File.WriteAllTextAsync(file, "1", Ct);
        _ = await repo.Git("add", "-A");
        await TempGitRepo.GitIn(repo.Path, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "a");
        File.SetLastWriteTimeUtc(file, File.GetLastWriteTimeUtc(file).AddMinutes(5));   // same content, new stat: a plain 'git status' would rewrite the index
        var changes = new GitWorktreeChanges();
        var before = await changes.Fingerprint(repo.Path, Ct);
        await Task.Delay(50, Ct);

        _ = await changes.Changed(repo.Path, (await repo.Git("rev-parse", "HEAD")).Trim(), Ct);

        Assert.Equal(before, await changes.Fingerprint(repo.Path, Ct), StringComparer.Ordinal);
    }
}
