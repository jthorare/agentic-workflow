using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>Where 'git worktree remove' runs, under the git settings that care, what it refuses and what else it leaves alone (issue 6131).</summary>
[Lane(TestLane.Integration)]
[Collection(ProcessEnvironment.Name)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeRemoveRepoFolderTests
{
    private const string Explicit = "[safe]\n\tbareRepository = explicit\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_remove_leaves_another_tree_whose_folder_is_away_registered()
    {
        using var repo = await TempGitRepo.Create();
        var (tree, moved) = (Beside(repo, "tree"), Beside(repo, "moved"));
        await Git(repo.Path, "worktree", "add", "-q", "--detach", tree);
        await Git(repo.Path, "worktree", "add", "-q", "--detach", moved);
        Directory.Move(moved, moved + "-away");   // as a drive that isn't mounted

        await Removed(tree);

        Directory.Move(moved + "-away", moved);
        await Git(moved, "status");   // git still knows it
    }

    [Fact]
    public async Task A_repo_trusted_by_safe_directory_still_removes_its_tree()
    {
        using var repo = await TempGitRepo.Create();
        var tree = Beside(repo, "tree");
        await Git(repo.Path, "worktree", "add", "-q", "--detach", tree);
        var (checkout, linked) = (await TempGitRepo.GitOut(repo.Path, "rev-parse", "--show-toplevel"), await TempGitRepo.GitOut(tree, "rev-parse", "--show-toplevel"));

        await Under(repo, $"[safe]\n\tdirectory = {checkout}\n\tdirectory = {linked}\n", otherOwner: true, () => Removed(tree));
    }

    [Fact]
    public async Task A_tree_of_a_bare_folder_behind_a_git_file_is_removed_when_bare_repos_must_be_named()
    {
        using var host = await TempGitRepo.Create();
        var (repo, tree) = (Beside(host, "layout"), Beside(host, "layout-tree"));
        _ = Directory.CreateDirectory(repo);
        await Git(host.Path, "clone", "-q", "--bare", host.Path, Path.Combine(repo, ".bare"));
        await File.WriteAllTextAsync(Path.Combine(repo, ".git"), "gitdir: ./.bare\n", Token);
        await Git(repo, "worktree", "add", "-q", "--detach", tree);

        await Under(host, Explicit, otherOwner: false, () => Removed(tree));
    }

    [Fact]
    public async Task A_tree_of_a_submodule_is_refused_and_stays()
    {
        using var host = await TempGitRepo.Create();
        using var library = await TempGitRepo.Create();
        var tree = Beside(host, "sub-tree");
        await Git(host.Path, "-c", "protocol.file.allow=always", "submodule", "add", "-q", library.Path, "sub");
        await Git(Path.Combine(host.Path, "sub"), "worktree", "add", "-q", "--detach", tree);

        await Refused(tree);
    }

    [Fact]
    public async Task A_tree_of_a_separate_git_folder_is_refused_and_stays()
    {
        using var host = await TempGitRepo.Create();
        var (repo, tree, store) = (Beside(host, "apart"), Beside(host, "apart-tree"), Beside(host, "store"));
        _ = Directory.CreateDirectory(repo);
        _ = Directory.CreateDirectory(store);
        await Git(repo, "init", "-q", "-b", "main", "--separate-git-dir", Path.Combine(store, "apart.git"));
        await Git(repo, "commit", "-q", "--allow-empty", "-m", "one");
        await Git(repo, "worktree", "add", "-q", "--detach", tree);

        await Refused(tree);
    }

    [Fact]
    public async Task A_tree_of_a_bare_repo_with_no_checkout_above_it_is_refused_and_stays()
    {
        using var host = await TempGitRepo.Create();
        var (bare, tree) = (Beside(host, "project.git"), Beside(host, "project-tree"));
        await Git(host.Path, "clone", "-q", "--bare", host.Path, bare);
        await Git(bare, "worktree", "add", "-q", "--detach", tree);

        await Refused(tree);
    }

    private static string Beside(TempGitRepo repo, string name) => Path.GetFullPath(Path.Combine(repo.Path, "..", name));

    private static Task Git(string directory, params string[] args) => TempGitRepo.GitAs(directory, args);

    private static Task Under(TempGitRepo repo, string config, bool otherOwner, Func<Task> act) =>
        SystemGitConfig.Under(Path.Combine(repo.Path, ".."), config, act, otherOwner);

    private static async Task Removed(string tree)
    {
        var removed = await new GitWorktrees().Remove(tree, Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.False(Directory.Exists(tree));
    }

    private static async Task Refused(string tree)
    {
        var removed = await new GitWorktrees().Remove(tree, Token);

        Assert.True(removed.IsError, "the tree was removed");
        Assert.Equal(SindriErrors.WorktreeGitFailed.Code, removed.Error.Code);
        Assert.True(Directory.Exists(tree), "the tree is gone");
    }
}
