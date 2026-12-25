using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>What 'git status' says nothing about and a remove would delete (issue 6131): an operation under way and changes in files git was told not to look at.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeUnfinishedTests
{
    private const string Assume = "--assume-unchanged";
    private const string Skip = "--skip-worktree";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("rebase")]
    [InlineData("merge")]
    [InlineData("cherry-pick")]
    [InlineData("revert")]
    [InlineData("bisect")]
    [InlineData("notes merge")]
    public async Task Remove_keeps_a_clean_tree_with_an_operation_under_way(string operation)
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Start(rig, tree.Path, operation);
        Assert.Empty(await TempGitRepo.GitOut(tree.Path, "status", "--porcelain"));

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.True(Directory.Exists(tree.Path), "the tree is gone");
        Assert.Equal(SindriErrors.WorktreeInUse.Code, removed.Error.Code);
        Assert.Contains("a " + operation + " is under way", removed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_conflicted_tree_is_refused_as_dirty_and_names_the_operation_too()
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Start(rig, tree.Path, "merge");
        await File.WriteAllTextAsync(Path.Combine(tree.Path, "hidden.txt"), "half merged\n", Token);

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("hidden.txt", removed.Error.Message, StringComparison.Ordinal);
        Assert.Contains("a merge is under way", removed.Error.Message, StringComparison.Ordinal);
    }

    // what 'git am' and a stopped run of several picks leave in the worktree's git folder
    [Theory]
    [InlineData("rebase-apply", "a rebase")]
    [InlineData("sequencer", "a cherry-pick or revert")]
    public async Task Remove_keeps_a_clean_tree_that_holds_this_folder(string folder, string operation)
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        _ = Directory.CreateDirectory(Path.Combine(await TempGitRepo.GitOut(tree.Path, "rev-parse", "--absolute-git-dir"), folder));

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeInUse.Code, removed.Error.Code);
        Assert.Contains(operation + " is under way", removed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_takes_a_tree_whose_notes_merge_has_ended()
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Start(rig, tree.Path, "notes merge");
        await TempGitRepo.GitIn(tree.Path, "notes", "--ref=x", "merge", "--abort");

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
    }

    [Fact]
    public async Task Remove_runs_no_fsmonitor_program_the_repos_config_names()
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Mark(tree.Path, Assume, "hidden.txt");
        var marker = await FsmonitorMarker.Set(rig.Repo, Path.Combine(rig.Repo.Path, ".."));

        var removed = await new GitWorktrees().Remove(tree.Path, Token);

        Assert.False(File.Exists(marker), "the repo's fsmonitor program ran");
        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
    }

    // why: the hidden-change check hashes through the clean filter, as git did when it added the file; a filter that is skipped must not make a change look clean
    [Theory]
    [InlineData("as committed\n", true)]
    [InlineData("work nobody saved\n", false)]
    public async Task A_marked_file_under_a_clean_filter_is_compared_through_it(string onDisk, bool removes)
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        _ = Directory.CreateDirectory(Path.Combine(rig.Repo.Path, ".git", "info"));
        await File.WriteAllTextAsync(Path.Combine(rig.Repo.Path, ".git", "info", "attributes"), "hidden.txt filter=strip\n", Token);
        _ = await rig.Repo.Git("config", "filter.strip.clean", "grep -v '^local '");
        await Mark(tree.Path, Assume, "hidden.txt");
        await File.WriteAllTextAsync(Path.Combine(tree.Path, "hidden.txt"), "local only\n" + onDisk, Token);

        var removed = await new GitWorktrees().Remove(tree.Path, Token);

        Assert.Equal(removes, removed.IsSuccess);
    }

    [Theory]
    [InlineData(Assume)]
    [InlineData(Skip)]
    public async Task Remove_keeps_a_tree_with_a_changed_marked_file_and_names_it(string mark)
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Mark(tree.Path, mark, "hidden.txt");
        await File.WriteAllTextAsync(Path.Combine(tree.Path, "hidden.txt"), "work nobody saved", Token);

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.True(File.Exists(Path.Combine(tree.Path, "hidden.txt")), "the change is gone");
        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("hidden.txt", removed.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Assume)]
    [InlineData(Skip)]
    public async Task Remove_takes_a_tree_whose_marked_files_are_unchanged(string mark)
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Mark(tree.Path, mark, "hidden.txt");
        await Mark(tree.Path, mark, "link");

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
    }

    [Theory]
    [InlineData(Assume, false)]
    [InlineData(Skip, true)]   // a sparse checkout leaves its skip-worktree files out: nothing of them is lost
    public async Task A_marked_file_that_is_missing_counts_as_a_change_only_when_assumed_unchanged(string mark, bool removes)
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Mark(tree.Path, mark, "hidden.txt");
        File.Delete(Path.Combine(tree.Path, "hidden.txt"));

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.Equal(removes, removed.IsSuccess);
        Assert.Equal(removes, !Directory.Exists(tree.Path));
    }

    [Fact]
    public async Task Remove_keeps_a_tree_with_a_marked_link_that_points_elsewhere_now()
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Mark(tree.Path, Assume, "link");
        File.Delete(Path.Combine(tree.Path, "link"));
        _ = File.CreateSymbolicLink(Path.Combine(tree.Path, "link"), "elsewhere");

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("link", removed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_keeps_a_tree_when_git_cannot_read_a_marked_file()
    {
        Assert.SkipWhen(string.Equals(Environment.UserName, "root", StringComparison.Ordinal), "root reads every file");
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Mark(tree.Path, Assume, "hidden.txt");
        File.SetUnixFileMode(Path.Combine(tree.Path, "hidden.txt"), UnixFileMode.None);

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.True(File.Exists(Path.Combine(tree.Path, "hidden.txt")), "the tree is gone");
        Assert.Equal(SindriErrors.WorktreeGitFailed.Code, removed.Error.Code);
    }

    [Fact]
    public async Task A_marked_link_whose_stored_target_git_cannot_read_is_unknown_not_changed()
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        await Mark(tree.Path, Assume, "link");
        var blob = await rig.Repo.Git("rev-parse", "HEAD:link");
        File.Delete(Path.Combine(rig.Repo.Path, ".git", "objects", blob[..2], blob[2..]));

        var removed = await new GitWorktrees().Remove(tree.Path, Token);

        Assert.True(Directory.Exists(tree.Path), "the tree is gone");
        Assert.Equal(SindriErrors.WorktreeGitFailed.Code, removed.Error.Code);
    }

    [Fact]
    public async Task Sweep_keeps_a_merged_tree_with_a_bisect_under_way()
    {
        using var rig = await WorktreeRig.Create();
        var tree = await Tree(rig);
        rig.MergedHeads[tree.WorktreeId!.Value.Value] = await TempGitRepo.GitOut(tree.Path, "rev-parse", "HEAD");
        await Start(rig, tree.Path, "bisect");

        var swept = await rig.Sweep(WorktreeRig.Human(), apply: true);

        Assert.True(Directory.Exists(tree.Path), "the tree is gone");
        Assert.Contains("bisect", Assert.Single(swept.Value.Skipped).Reason, StringComparison.Ordinal);
    }

    // a tree on two commits that main holds, so nothing but the state under test keeps it
    private static async Task<WorktreeView> Tree(WorktreeRig rig)
    {
        await File.WriteAllTextAsync(Path.Combine(rig.Repo.Path, "hidden.txt"), "as committed\n", Token);
        _ = File.CreateSymbolicLink(Path.Combine(rig.Repo.Path, "link"), "hidden.txt");
        _ = await rig.Repo.Git("add", "hidden.txt", "link");
        _ = await rig.CommitOnMain("files");
        return (await rig.Create(WorktreeRig.Human(), "feat/unfinished")).Value;
    }

    private static Task Mark(string tree, string mark, string file) => TempGitRepo.GitIn(tree, "update-index", mark, "--", file);

    private static async Task Start(WorktreeRig rig, string tree, string operation)
    {
        // a second commit on HEAD's change: merging or picking it changes nothing, so the tree stays clean
        var side = await rig.Repo.Git("-C", tree, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit-tree", "HEAD^{tree}", "-p", "HEAD~1", "-m", "side");
        if (string.Equals(operation, "notes merge", StringComparison.Ordinal))
        {
            _ = await rig.Repo.Git("-C", tree, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "notes", "--ref=x", "add", "-m", "one");
            _ = await rig.Repo.Git("-C", tree, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "notes", "--ref=y", "add", "-m", "two");
        }

        string[] args = operation switch
        {
            "rebase" => ["rebase", "--exec", "false", "HEAD~1"],
            "merge" => ["merge", "--no-ff", "--no-commit", "-s", "ours", side],
            "cherry-pick" => ["cherry-pick", side],
            "revert" => ["revert", "--no-commit", "HEAD"],
            "notes merge" => ["notes", "--ref=x", "merge", "y"],
            _ => ["bisect", "start"],
        };
        _ = await rig.Repo.Run(["-C", tree, "-c", "user.email=test@example.invalid", "-c", "user.name=test", .. args]);   // why: rebase and cherry-pick stop with an exit code, which is the state under test
        if (string.Equals(operation, "revert", StringComparison.Ordinal))
        {
            await TempGitRepo.GitIn(tree, "checkout", "-q", "HEAD", "--", ".");
        }
    }
}
