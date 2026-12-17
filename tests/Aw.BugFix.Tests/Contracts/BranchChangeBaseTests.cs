using Aw.BugFix.Infrastructure;
using Aw.Kernel.Testing;

namespace Aw.BugFix.Tests.Contracts;

/// <summary>
/// The red branch's own change (the judge's first diff) starts where the red branch left its parent branch, not at main: a red on a
/// branch stacked on another PR branch shows its own commits and none of the lower branch's (#5169).
/// </summary>
[Lane(TestLane.Integration)]
public sealed class BranchChangeBaseTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly GitProcess _git = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_red_on_a_stacked_branch_shows_the_red_and_none_of_the_lower_branchs_files()
    {
        var root = NewRepo();
        Branch(root, "lower", "main");
        _ = Commit(root, "lower/a.txt");
        _ = Commit(root, "lower/b.txt");
        Branch(root, "red", "lower");
        var baseline = Commit(root, "tests/red.txt");

        var change = Change(root, baseline);

        Holds(change, "tests/red.txt");
        Lacks(change, "lower/a.txt", "lower/b.txt");
    }

    [Fact]
    public void A_red_cut_from_main_shows_its_own_change_as_before()
    {
        var root = NewRepo();
        Branch(root, "red", "main");
        var baseline = Commit(root, "tests/red.txt");

        var change = Change(root, baseline);

        Holds(change, "tests/red.txt");
        Lacks(change, "src/base.txt");
    }

    [Fact]
    public void A_red_of_several_commits_on_a_stacked_branch_shows_every_red_commit_and_none_of_the_lower_branchs_files()
    {
        var root = NewRepo();
        Branch(root, "lower", "main");
        _ = Commit(root, "lower/a.txt");
        Branch(root, "red", "lower");
        _ = Commit(root, "tests/red.txt");
        var baseline = Commit(root, "src/wiring.txt");

        var change = Change(root, baseline);

        Holds(change, "tests/red.txt", "src/wiring.txt");
        Lacks(change, "lower/a.txt");
    }

    [Fact]
    public void A_red_of_several_commits_cut_from_main_shows_every_red_commit()
    {
        var root = NewRepo();
        Branch(root, "red", "main");
        _ = Commit(root, "tests/red.txt");
        var baseline = Commit(root, "src/wiring.txt");

        var change = Change(root, baseline);

        Holds(change, "tests/red.txt", "src/wiring.txt");
    }

    [Fact]
    public void A_red_cut_from_main_that_merged_main_before_the_baseline_shows_the_red_and_not_mains_files()
    {
        var root = NewRepo();
        Branch(root, "red", "main");
        _ = Commit(root, "tests/red.txt");
        _ = TempDirectory.Git(root, "checkout", "-q", "main");
        _ = Commit(root, "main/later.txt");
        _ = TempDirectory.Git(root, "checkout", "-q", "red");
        _ = TempDirectory.Git(root, "merge", "-q", "--no-edit", "main");
        var baseline = Commit(root, "src/wiring.txt");

        var change = Change(root, baseline);

        Holds(change, "tests/red.txt", "src/wiring.txt");
        Lacks(change, "main/later.txt");
    }

    [Fact]
    public void A_stacked_red_that_merged_main_before_the_baseline_shows_the_red_and_neither_the_lower_branchs_files_nor_mains()
    {
        var root = NewRepo();
        Branch(root, "lower", "main");
        _ = Commit(root, "lower/a.txt");
        Branch(root, "red", "lower");
        _ = Commit(root, "tests/red.txt");
        _ = TempDirectory.Git(root, "checkout", "-q", "main");
        _ = Commit(root, "main/later.txt");
        _ = TempDirectory.Git(root, "checkout", "-q", "red");
        _ = TempDirectory.Git(root, "merge", "-q", "--no-edit", "main");   // the baseline is this merge commit
        var baseline = TempDirectory.Git(root, "rev-parse", "HEAD");

        var change = Change(root, baseline);

        Holds(change, "tests/red.txt");
        Lacks(change, "lower/a.txt", "main/later.txt");
    }

    private string NewRepo() => _temp.Repo("repo", new Dictionary<string, string>(StringComparer.Ordinal) { ["src/base.txt"] = "base\n" });

    private static void Branch(string root, string name, string from) =>
        _ = TempDirectory.Git(root, "checkout", "-q", "-b", name, from);

    private static string Commit(string root, string file)
    {
        TempDirectory.Write(root, file, file + "\n");
        _ = TempDirectory.Git(root, "add", "-A");
        _ = TempDirectory.Git(root, "commit", "-q", "-m", "add " + file);
        return TempDirectory.Git(root, "rev-parse", "HEAD");
    }

    private (string Stat, string Full) Change(string root, string baseline)
    {
        var change = _git.BranchChange(root, baseline);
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
