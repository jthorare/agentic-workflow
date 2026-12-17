using Aw.BugFix.Infrastructure;
using Aw.Kernel.Testing;

namespace Aw.BugFix.Tests.Contracts;

/// <summary>
/// Which refs may be the red's parent branch (#5169): a branch main already holds is never one, and neither is an earlier pushed
/// state of the red's own branch.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class BranchChangeRefRulesTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly GitProcess _git = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void An_old_branch_main_already_holds_is_not_the_base_of_a_red_cut_from_main()
    {
        var root = _temp.Repo("repo", new Dictionary<string, string>(StringComparer.Ordinal) { ["src/base.txt"] = "base\n" });
        _ = TempDirectory.Git(root, "checkout", "-q", "-b", "old", "main");
        _ = Commit(root, "old/a.txt");
        _ = TempDirectory.Git(root, "checkout", "-q", "main");
        _ = TempDirectory.Git(root, "merge", "-q", "--no-ff", "--no-edit", "old");
        _ = Commit(root, "main/after.txt");   // main moves on past the old branch's tip
        _ = TempDirectory.Git(root, "checkout", "-q", "-b", "red", "main");
        var baseline = Commit(root, "tests/red.txt");

        var change = _git.BranchChange(root, baseline);

        Assert.True(change.IsSuccess);
        Assert.Contains("tests/red.txt", change.Value.Stat, StringComparison.Ordinal);
        Assert.DoesNotContain("main/after.txt", change.Value.Stat, StringComparison.Ordinal);
        Assert.DoesNotContain("old/a.txt", change.Value.Stat, StringComparison.Ordinal);
    }

    [Fact]
    public void An_earlier_pushed_state_of_the_reds_own_branch_is_not_the_base()
    {
        var root = _temp.Repo("repo", new Dictionary<string, string>(StringComparer.Ordinal) { ["src/base.txt"] = "base\n" });
        _ = TempDirectory.Git(root, "checkout", "-q", "-b", "lower", "main");
        _ = Commit(root, "lower/a.txt");
        _ = TempDirectory.Git(root, "checkout", "-q", "-b", "bugfix/x", "lower");
        var first = Commit(root, "tests/red.txt");
        _ = TempDirectory.Git(root, "update-ref", "refs/remotes/origin/bugfix/x", first);   // pushed after the first red commit
        var baseline = Commit(root, "src/wiring.txt");

        var change = _git.BranchChange(root, baseline);

        Assert.True(change.IsSuccess);
        Assert.Contains("tests/red.txt", change.Value.Stat, StringComparison.Ordinal);
        Assert.Contains("src/wiring.txt", change.Value.Stat, StringComparison.Ordinal);
        Assert.DoesNotContain("lower/a.txt", change.Value.Stat, StringComparison.Ordinal);
    }

    [Fact]
    public void An_earlier_pushed_state_of_the_reds_own_branch_is_not_the_base_when_the_branch_has_fix_commits_past_the_baseline()
    {
        var root = _temp.Repo("repo", new Dictionary<string, string>(StringComparer.Ordinal) { ["src/base.txt"] = "base\n" });
        _ = TempDirectory.Git(root, "checkout", "-q", "-b", "lower", "main");
        _ = Commit(root, "lower/a.txt");
        _ = TempDirectory.Git(root, "checkout", "-q", "-b", "bugfix/x", "lower");
        var first = Commit(root, "tests/red.txt");
        _ = TempDirectory.Git(root, "update-ref", "refs/remotes/origin/bugfix/x", first);
        var baseline = Commit(root, "src/wiring.txt");
        _ = Commit(root, "src/fix.txt");   // the fix, past the baseline: no ref points at the baseline now

        var change = _git.BranchChange(root, baseline);

        Assert.True(change.IsSuccess);
        Assert.Contains("tests/red.txt", change.Value.Stat, StringComparison.Ordinal);
        Assert.Contains("src/wiring.txt", change.Value.Stat, StringComparison.Ordinal);
        Assert.DoesNotContain("src/fix.txt", change.Value.Stat, StringComparison.Ordinal);
        Assert.DoesNotContain("lower/a.txt", change.Value.Stat, StringComparison.Ordinal);
    }

    private static string Commit(string root, string file)
    {
        TempDirectory.Write(root, file, file + "\n");
        _ = TempDirectory.Git(root, "add", "-A");
        _ = TempDirectory.Git(root, "commit", "-q", "-m", "add " + file);
        return TempDirectory.Git(root, "rev-parse", "HEAD");
    }
}
