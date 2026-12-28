using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Workflow.Effects;
using Aw.Sindri.Tests.Worktrees;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A start at a path that git still has an entry for although its folder is gone, or that another start has just finished, against a real temp repo.</summary>
[Lane(TestLane.Integration)]
public sealed class LaunchWorktreeOldEntryTests : IDisposable
{
    private readonly List<TempGitRepo> _repos = [];

    public void Dispose()
    {
        foreach (var repo in _repos)
        {
            repo.Dispose();
        }
    }

    [Fact]
    public async Task A_detached_add_at_a_path_that_somebody_else_has_leaves_their_worktree_registered()
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        _ = await repo.Git("worktree", "add", "-q", "--detach", worktree);
        _ = await repo.Git("worktree", "lock", worktree);   // theirs, on a disk that is away
        Directory.Delete(worktree, recursive: true);

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree, Attended = false }, TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, error?.Code);
        Assert.Contains(worktree, await repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
        Assert.Contains("worktree unlock", error!.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("could not all be removed", error.Message, StringComparison.Ordinal);

        Assert.DoesNotContain("worktree remove", error.Message, StringComparison.Ordinal);

        _ = await repo.Git("worktree", "unlock", worktree);   // the command the message gives
        Assert.Null(await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree, Attended = false }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_create_at_a_locked_path_whose_folder_is_gone_says_how_to_free_it()
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        _ = await repo.Git("worktree", "add", "-q", "-b", "work", worktree);
        _ = await repo.Git("worktree", "lock", worktree);
        Directory.Delete(worktree, recursive: true);
        var request = new WorktreeRequest(repo.Path, await repo.Git("rev-parse", "HEAD"), "work", worktree);

        var made = await new GitWorktrees().Create(request, TestContext.Current.CancellationToken);

        Assert.True(made.IsError);
        Assert.Contains("worktree unlock", made.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("worktree remove", made.Error.Message, StringComparison.Ordinal);   // a hand remove would drop commits that the next start looks for
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deleted_worktree_does_not_block_its_path_and_no_other_entry_is_pruned(bool attended)
    {
        var repo = await Repo();
        var worktrees = Path.Combine(repo.Path, ".claude", "worktrees");
        var (worktree, other) = (Path.Combine(worktrees, "step-1"), Path.Combine(worktrees, "step-2"));
        _ = await repo.Git("worktree", "add", "-q", "--detach", worktree);
        _ = await repo.Git("worktree", "add", "-q", "--detach", other);
        Directory.Delete(worktree, recursive: true);
        Directory.Move(other, other + "-away");

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree, Attended = attended }, TestContext.Current.CancellationToken);

        Assert.Null(error);
        Assert.True(Directory.Exists(worktree));
        Assert.Contains(other, await repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]    // a graph node's and an attended open's: on a branch
    [InlineData(false)]   // a skill trial's: detached
    public async Task A_start_keeps_the_entry_that_is_the_only_name_of_a_commit(bool attended)
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        _ = await repo.Git("worktree", "add", "-q", "--detach", worktree);
        _ = await repo.Git([.. CutOffRig.Identity, "-C", worktree, "commit", "-q", "--allow-empty", "-m", "theirs"]);
        var head = await repo.Git("-C", worktree, "rev-parse", "HEAD");
        Directory.Delete(worktree, recursive: true);
        var request = A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree, Attended = attended };

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, error?.Code);
        Assert.Contains($"git -C {repo.Path} branch <name> {head}", error!.Message, StringComparison.Ordinal);
        Assert.Contains($"git -C {repo.Path} worktree repair", error.Message, StringComparison.Ordinal);
        Assert.Contains(head, await repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);

        _ = await repo.Git("branch", "saved", head);   // the repair that the message names
        Assert.Null(await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, TestContext.Current.CancellationToken));
    }

    // why: a 'worktree add' that was killed before it wrote HEAD leaves zeros, which name no commit that could be lost
    [Fact]
    public async Task A_gone_entry_whose_HEAD_was_never_written_does_not_block_its_path()
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        _ = await repo.Git("worktree", "add", "-q", "--detach", worktree);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, ".git", "worktrees", "step-1", "HEAD"), new string('0', 40) + "\n", TestContext.Current.CancellationToken);
        Directory.Delete(worktree, recursive: true);

        var error = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), A.LaunchRequest().Build() with { RepoPath = repo.Path, Worktree = worktree, Attended = false }, TestContext.Current.CancellationToken);

        Assert.Null(error);
        Assert.True(Directory.Exists(worktree));
    }

    // why: another start can make the tree between the look at the folder and the removal of an old entry
    [Fact]
    public async Task Freeing_a_path_leaves_a_tree_that_another_start_finished()
    {
        var repo = await Repo();
        var worktree = Path.Combine(repo.Path, ".claude", "worktrees", "step-1");
        _ = await repo.Git("worktree", "add", "-q", "--detach", worktree);

        var error = await GoneEntry.Freed(repo.Path, worktree, TestContext.Current.CancellationToken);

        Assert.Null(error);
        Assert.True(Directory.Exists(worktree), "their tree is gone");
    }

    private async Task<TempGitRepo> Repo()
    {
        var repo = await TempGitRepo.Create();
        _repos.Add(repo);
        return repo;
    }
}
