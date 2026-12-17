using Aw.BugFix.Infrastructure;
using Aw.Kernel.Testing;

namespace Aw.BugFix.Tests.Contracts;

/// <summary>
/// The red branch's own change (the judge's first diff) starts at the commit the caller named as the red's base, so a red on a branch
/// stacked on another PR branch shows its own commits and none of the lower branch's (#5169, #5313). With no base named it starts where
/// the red left main, whatever other branches point at.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class BranchChangeBaseTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly GitProcess _git = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_stacked_red_with_its_base_named_shows_the_red_and_none_of_the_lower_branchs_files()
    {
        var root = NewRepo();
        var lower = Lower(root);
        Branch(root, "red", "lower");
        _ = Commit(root, "tests/red.txt");
        var baseline = Commit(root, "src/wiring.txt");
        MoveOn(root, "lower");

        var change = Change(root, baseline, lower);

        Holds(change, "tests/red.txt", "src/wiring.txt");
        Lacks(change, "lower/a.txt", "lower/moved-on.txt");
    }

    [Fact]
    public void A_stacked_red_with_its_base_named_shows_the_same_change_when_the_lower_branch_is_deleted()
    {
        var root = NewRepo();
        var lower = Lower(root);
        Branch(root, "red", "lower");
        var baseline = Commit(root, "tests/red.txt");
        _ = TempDirectory.Git(root, "branch", "-q", "-D", "lower");

        var change = Change(root, baseline, lower);

        Holds(change, "tests/red.txt");
        Lacks(change, "lower/a.txt");
    }

    [Fact]
    public void A_stacked_red_that_merged_main_before_the_baseline_shows_neither_the_lower_branchs_files_nor_mains()
    {
        var root = NewRepo();
        var lower = Lower(root);
        Branch(root, "red", "lower");
        _ = Commit(root, "tests/red.txt");
        MoveOn(root, "main");
        _ = TempDirectory.Git(root, "checkout", "-q", "red");
        _ = TempDirectory.Git(root, "merge", "-q", "--no-edit", "main");   // the baseline is this merge commit
        var baseline = TempDirectory.Git(root, "rev-parse", "HEAD");
        MoveOn(root, "lower");

        var change = Change(root, baseline, lower);

        Holds(change, "tests/red.txt");
        Lacks(change, "lower/a.txt", "main/moved-on.txt");
    }

    [Fact]
    public void A_main_merge_the_red_resolved_by_hand_still_leaves_mains_other_files_out()
    {
        var root = NewRepo();
        Branch(root, "lower", "main");
        TempDirectory.Write(root, "src/base.txt", "lower's line\n");
        var lower = Commit(root, "lower/a.txt");
        Branch(root, "red", "lower");
        _ = Commit(root, "tests/red.txt");
        _ = TempDirectory.Git(root, "checkout", "-q", "main");
        TempDirectory.Write(root, "src/base.txt", "main's line\n");
        MoveOn(root, "main");
        _ = TempDirectory.Git(root, "checkout", "-q", "red");
        _ = TempDirectory.Git(root, "merge", "-q", "--no-edit", "main");   // stops on src/base.txt
        var baseline = Commit(root, "src/base.txt");   // the resolution, committed as the merge
        Assert.Contains(" ", TempDirectory.Git(root, "show", "-s", "--format=%P", baseline), StringComparison.Ordinal);   // two parents

        var change = Change(root, baseline, lower);

        Holds(change, "tests/red.txt", "src/base.txt");
        Lacks(change, "lower/a.txt", "main/moved-on.txt");
    }

    [Fact]
    public void A_stacked_red_with_no_base_named_starts_where_it_left_main()
    {
        var root = NewRepo();
        _ = Lower(root);
        Branch(root, "red", "lower");
        var baseline = Commit(root, "tests/red.txt");

        var change = Change(root, baseline, redBase: null);

        Holds(change, "tests/red.txt", "lower/a.txt");
    }

    [Fact]
    public void A_backup_branch_of_the_first_red_commit_hides_nothing_of_a_red_cut_from_main()
    {
        var root = NewRepo();
        Branch(root, "red", "main");
        _ = Commit(root, "tests/red.txt");
        _ = TempDirectory.Git(root, "branch", "red-backup");
        var baseline = Commit(root, "src/wiring.txt");

        var change = Change(root, baseline, redBase: null);

        Holds(change, "tests/red.txt", "src/wiring.txt");
        Lacks(change, "src/base.txt");
    }

    [Fact]
    public void A_red_cut_from_main_that_merged_main_before_the_baseline_shows_the_red_and_not_mains_files()
    {
        var root = NewRepo();
        Branch(root, "red", "main");
        _ = Commit(root, "tests/red.txt");
        MoveOn(root, "main");
        _ = TempDirectory.Git(root, "checkout", "-q", "red");
        _ = TempDirectory.Git(root, "merge", "-q", "--no-edit", "main");
        var baseline = Commit(root, "src/wiring.txt");

        var change = Change(root, baseline, redBase: null);

        Holds(change, "tests/red.txt", "src/wiring.txt");
        Lacks(change, "main/moved-on.txt");
    }

    private string NewRepo() => _temp.Repo("repo", new Dictionary<string, string>(StringComparer.Ordinal) { ["src/base.txt"] = "base\n" });

    // The lower PR branch: one commit on main. Returns its tip, the commit a red is cut from.
    private static string Lower(string root)
    {
        Branch(root, "lower", "main");
        return Commit(root, "lower/a.txt");
    }

    // One more commit on a branch after the red was cut; leaves that branch checked out.
    private static void MoveOn(string root, string branch)
    {
        _ = TempDirectory.Git(root, "checkout", "-q", branch);
        _ = Commit(root, branch + "/moved-on.txt");
    }

    private static void Branch(string root, string name, string from) =>
        _ = TempDirectory.Git(root, "checkout", "-q", "-b", name, from);

    private static string Commit(string root, string file)
    {
        TempDirectory.Write(root, file, file + "\n");
        _ = TempDirectory.Git(root, "add", "-A");
        _ = TempDirectory.Git(root, "commit", "-q", "-m", "add " + file);
        return TempDirectory.Git(root, "rev-parse", "HEAD");
    }

    private (string Stat, string Full) Change(string root, string baseline, string? redBase)
    {
        var change = _git.BranchChange(root, baseline, redBase);
        Assert.True(change.IsSuccess);
        return (change.Value.Stat, change.Value.Full ?? string.Empty);
    }

    private static void Holds((string Stat, string Full) change, params string[] files)
    {
        foreach (var file in files)
        {
            Assert.True(change.Stat.Contains(file, StringComparison.Ordinal), $"the red's change lacks {file}; stat was:\n{change.Stat}");
            Assert.True(change.Full.Contains(file, StringComparison.Ordinal), $"the red's full diff lacks {file}");
        }
    }

    private static void Lacks((string Stat, string Full) change, params string[] files)
    {
        foreach (var file in files)
        {
            Assert.False(change.Stat.Contains(file, StringComparison.Ordinal), $"the red's change holds {file}, which is not the red's; stat was:\n{change.Stat}");
            Assert.False(change.Full.Contains(file, StringComparison.Ordinal), $"the red's full diff holds {file}, which is not the red's");
        }
    }
}
