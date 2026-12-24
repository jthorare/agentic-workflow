using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The executable bit of a marked file, a repo that keeps its refs in reftables and the skill trial's remove (issues 6131 and 6255).</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeUnfinishedEdgeTests
{
    private const UnixFileMode Plain = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode Runs = Plain | UnixFileMode.UserExecute;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("run.sh", Plain)]
    [InlineData("notes.txt", Runs)]
    public async Task Remove_keeps_a_tree_whose_marked_file_changed_its_executable_bit(string file, UnixFileMode mode)
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig, file, "true");
        File.SetUnixFileMode(Path.Combine(tree.Path, file), mode);

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains(file, removed.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("run.sh", Runs, "true")]
    [InlineData("notes.txt", Plain, "true")]
    [InlineData("notes.txt", Runs, "false")]   // the repo says modes don't count
    public async Task Remove_takes_a_tree_whose_marked_file_mode_does_not_count(string file, UnixFileMode mode, string fileMode)
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig, file, fileMode);
        File.SetUnixFileMode(Path.Combine(tree.Path, file), mode);

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
    }

    [Theory]
    [InlineData("cherry-pick")]
    [InlineData("revert")]
    [InlineData("notes merge")]
    public async Task A_repo_with_reftables_keeps_a_tree_with_an_operation_under_way(string operation)
    {
        using var host = await TempGitRepo.Create();
        var repo = Path.Combine(host.Path, "..", "reftable");
        var tree = Path.Combine(host.Path, "..", "tree");
        _ = Directory.CreateDirectory(repo);
        var (exit, _, error) = await host.Run("-C", repo, "init", "-q", "--ref-format=reftable", "-b", "main");
        Assert.SkipWhen(exit != 0, "this git has no reftable format: " + error);
        await Git(repo, "commit", "-q", "--allow-empty", "-m", "one");
        await File.WriteAllTextAsync(Path.Combine(repo, "a.txt"), "a\n", Token);
        await Git(repo, "add", "a.txt");
        await Git(repo, "commit", "-q", "-m", "two");
        await Git(repo, "worktree", "add", "-q", "--detach", tree);
        await Start(host, tree, operation);

        var removed = await new GitWorktrees().Remove(tree, Token);

        Assert.True(Directory.Exists(tree), "the tree is gone");
        Assert.Equal(SindriErrors.WorktreeInUse.Code, removed.Error.Code);
        Assert.Contains("a " + operation + " is under way", removed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_skill_trials_remove_keeps_a_tree_with_a_bisect_under_way_and_says_why()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/trial")).Value;
        await TempGitRepo.GitIn(tree.Path, "bisect", "start");
        var warnings = new List<string>();

        await LaunchWorktree.Remove(rig.Repo.Path, tree.Path, warnings.Add);

        Assert.True(Directory.Exists(tree.Path), "the tree is gone");
        Assert.Contains("a bisect is under way", Assert.Single(warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_changed_tree_with_unpushed_commits_names_the_operation_under_way()
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig, "notes.txt", "true");
        await Git(tree.Path, "commit", "-q", "--allow-empty", "-m", "local only");
        var side = await rig.Repo.Git("-C", tree.Path, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit-tree", "HEAD^{tree}", "-p", "HEAD~1", "-m", "side");
        await Git(tree.Path, "merge", "-q", "--no-ff", "--no-commit", "-s", "ours", side);
        await File.WriteAllTextAsync(Path.Combine(tree.Path, "new.txt"), "x", Token);

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("a merge is under way", removed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_takes_a_clean_tree_of_a_repo_with_a_separate_git_directory()
    {
        using var host = await TempGitRepo.Create();
        var repo = Path.Combine(host.Path, "..", "apart");
        var tree = Path.Combine(host.Path, "..", "apart-tree");
        var store = Path.Combine(host.Path, "..", "store");
        _ = Directory.CreateDirectory(repo);
        _ = Directory.CreateDirectory(store);
        await Git(repo, "init", "-q", "-b", "main", "--separate-git-dir", Path.Combine(store, "apart.git"));
        await Git(repo, "commit", "-q", "--allow-empty", "-m", "one");
        await Git(repo, "worktree", "add", "-q", "--detach", tree);

        var removed = await new GitWorktrees().Remove(tree, Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.False(Directory.Exists(tree));
    }

    // a tree with 'run.sh' (executable) and 'notes.txt' (not), one of them marked assume-unchanged
    private static async Task<WorktreeView> Tree(WorktreeRig rig, string marked, string fileMode)
    {
        _ = await rig.Repo.Git("config", "core.filemode", "true");
        await File.WriteAllTextAsync(Path.Combine(rig.Repo.Path, "run.sh"), "echo\n", Token);
        await File.WriteAllTextAsync(Path.Combine(rig.Repo.Path, "notes.txt"), "notes\n", Token);
        File.SetUnixFileMode(Path.Combine(rig.Repo.Path, "run.sh"), Runs);
        _ = await rig.Repo.Git("add", "run.sh", "notes.txt");
        _ = await rig.CommitOnMain("files");
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/mode")).Value;
        await TempGitRepo.GitIn(tree.Path, "update-index", "--assume-unchanged", "--", marked);
        _ = await rig.Repo.Git("config", "core.filemode", fileMode);
        return tree;
    }

    private static Task Git(string directory, params string[] args) =>
        TempGitRepo.GitIn(directory, ["-c", "user.email=test@example.invalid", "-c", "user.name=test", .. args]);

    private static async Task Start(TempGitRepo host, string tree, string operation)
    {
        if (string.Equals(operation, "notes merge", StringComparison.Ordinal))
        {
            await Git(tree, "notes", "--ref=x", "add", "-m", "one");
            await Git(tree, "notes", "--ref=y", "add", "-m", "two");
        }

        string[] args = operation switch
        {
            "cherry-pick" => ["cherry-pick", "HEAD"],
            "revert" => ["revert", "--no-commit", "HEAD"],
            _ => ["notes", "--ref=x", "merge", "y"],
        };
        _ = await host.Run(["-C", tree, "-c", "user.email=test@example.invalid", "-c", "user.name=test", .. args]);   // why: cherry-pick and the notes merge stop with an exit code, which is the state under test
        if (string.Equals(operation, "revert", StringComparison.Ordinal))
        {
            await Git(tree, "checkout", "-q", "HEAD", "--", ".");
        }
    }
}
