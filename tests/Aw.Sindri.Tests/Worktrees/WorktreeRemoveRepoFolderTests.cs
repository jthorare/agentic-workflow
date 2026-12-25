using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>Where 'git worktree remove' runs, under the git settings that care, and what else it leaves alone (issue 6131).</summary>
[Lane(TestLane.Integration)]
[Collection(ProcessEnvironment.Name)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeRemoveRepoFolderTests
{
    private const string SystemConfig = "GIT_CONFIG_SYSTEM";
    private const string OtherOwner = "GIT_TEST_ASSUME_DIFFERENT_OWNER";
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
    public async Task A_tree_of_a_separate_git_folder_is_removed_when_bare_repos_must_be_named()
    {
        using var host = await TempGitRepo.Create();
        var (repo, tree, store) = (Beside(host, "apart"), Beside(host, "apart-tree"), Beside(host, "store"));
        _ = Directory.CreateDirectory(repo);
        _ = Directory.CreateDirectory(store);
        await Git(repo, "init", "-q", "-b", "main", "--separate-git-dir", Path.Combine(store, "apart.git"));
        await Git(repo, "commit", "-q", "--allow-empty", "-m", "one");
        await Git(repo, "worktree", "add", "-q", "--detach", tree);

        await Under(host, Explicit, otherOwner: false, () => Removed(tree));
    }

    private static string Beside(TempGitRepo repo, string name) => Path.GetFullPath(Path.Combine(repo.Path, "..", name));

    private static Task Git(string directory, params string[] args) =>
        TempGitRepo.GitIn(directory, ["-c", "user.email=test@example.invalid", "-c", "user.name=test", .. args]);

    private static async Task Removed(string tree)
    {
        var removed = await new GitWorktrees().Remove(tree, Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.False(Directory.Exists(tree));
    }

    // git reads these as the machine's own settings; the variables are put back afterwards
    private static async Task Under(TempGitRepo repo, string config, bool otherOwner, Func<Task> act)
    {
        var system = Beside(repo, "system.gitconfig");
        await File.WriteAllTextAsync(system, config, Token);
        var (systemBefore, ownerBefore) = (Environment.GetEnvironmentVariable(SystemConfig), Environment.GetEnvironmentVariable(OtherOwner));
        Environment.SetEnvironmentVariable(SystemConfig, system);
        Environment.SetEnvironmentVariable(OtherOwner, otherOwner ? "1" : null);
        try
        {
            await act();
        }
        finally
        {
            Environment.SetEnvironmentVariable(SystemConfig, systemBefore);
            Environment.SetEnvironmentVariable(OtherOwner, ownerBefore);
        }
    }
}
