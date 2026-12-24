using System.Globalization;
using System.Text.Json;
using Aw.BugFix.Tests.Contracts;
using Aw.Kernel.Testing;

namespace Aw.BugFix.Tests.Cli;

/// <summary>A red on a branch stacked on another PR branch, through the CLI: --red-base decides where the judge's diff starts (#5169, #5313).</summary>
[Lane(TestLane.Integration)]
public sealed class RedBaseJudgeInputTests : IDisposable
{
    private const string Branch = "bugfix-eng-1-a1";

    private readonly CliWorkspace _w = new();

    public void Dispose() => _w.Dispose();

    [Fact]
    public void The_judge_sees_the_red_and_the_fix_and_not_the_lower_branch_even_after_it_moved_on()
    {
        var lower = StackedRed();
        Reproduce("--red-base", "lower");
        LowerMovesOn();

        var (stat, full) = JudgeInput();

        Assert.Equal(lower, RedBase());
        foreach (var shown in new[] { "src/wiring.txt", "src/app.txt" })
        {
            Assert.Contains(shown, stat, StringComparison.Ordinal);
            Assert.Contains(shown, full, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("lower/", stat, StringComparison.Ordinal);
        Assert.DoesNotContain("lower/", full, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lower_branch_that_already_moved_on_is_refused_with_the_commit_to_type()
    {
        var lower = StackedRed();
        LowerMovesOn();
        var evidence = FailingRun();

        var (exit, _, error) = _w.Run(ReproduceArgs(evidence, "--red-base", "lower"));

        Assert.Equal(3, exit);
        Assert.StartsWith("refused:", error, StringComparison.Ordinal);
        Assert.Contains("(AW-BUGFIX-025)", error, StringComparison.Ordinal);
        Assert.Contains($"--red-base {lower}", error, StringComparison.Ordinal);
        _ = Ok(ReproduceArgs(evidence, "--red-base", lower));
        Assert.Equal(lower, RedBase());
    }

    // main <- lower (lower/a.txt) <- red (src/wiring.txt, checked out). Returns the commit the red was cut from.
    private string StackedRed()
    {
        _ = TempDirectory.Git(_w.Repo, "checkout", "-q", "-b", "lower");
        var lower = Commit("lower/a.txt");
        _ = TempDirectory.Git(_w.Repo, "checkout", "-q", "-b", "red");
        _ = Commit("src/wiring.txt");
        return lower;
    }

    private void LowerMovesOn()
    {
        _ = TempDirectory.Git(_w.Repo, "checkout", "-q", "lower");
        _ = Commit("lower/moved-on.txt");
        _ = TempDirectory.Git(_w.Repo, "checkout", "-q", "red");
    }

    private string Commit(string file)
    {
        TempDirectory.Write(_w.Repo, file, file + "\n");
        _ = TempDirectory.Git(_w.Repo, "add", "-A");
        _ = TempDirectory.Git(_w.Repo, "commit", "-q", "-m", "add " + file);
        return TempDirectory.Git(_w.Repo, "rev-parse", "HEAD");
    }

    private string FailingRun()
    {
        _ = Ok("init", "--state", _w.State, "--ticket", _w.Ticket);
        _ = Ok("advance", "investigate", "--state", _w.State, "--evidence", _w.Handoff);
        return Evidence(_w.Repo);
    }

    private void Reproduce(params string[] extra) => _ = Ok(ReproduceArgs(FailingRun(), extra));

    private string[] ReproduceArgs(string evidence, params string[] extra) =>
        ["advance", "reproduce", "--state", _w.State, "--evidence", evidence, "--check", "tests/bug.test.sh", .. extra];

    private string Evidence(string directory) =>
        Ok("run-test", "--state", _w.State, "--check", "tests/bug.test.sh", "--cwd", directory, "--", "bash", "tests/bug.test.sh").GetProperty("evidence").GetString()!; // why: run-test always prints its evidence path.

    private string? RedBase() => Ok("status", "--state", _w.State).GetProperty("baseline").GetProperty("redBase").GetString();

    // The fix, recorded and run; no judge binary, so no verdict, but the input written for it stays in the state directory.
    private (string Stat, string Full) JudgeInput()
    {
        _ = Ok("start-attempt", "--state", _w.State, "--mode", "A");
        var worktree = _w.Fix(Branch);
        _ = Ok("record-candidate", "--state", _w.State, "--branch", Branch, "--cwd", worktree);
        _ = Ok("record-run", "c1", "--state", _w.State, "--evidence", Evidence(worktree));
        _ = _w.RunWith(new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_JUDGE_BIN"] = Path.Combine(_w.Root, "no-such-judge") }, "judge", "c1", "--state", _w.State);
        using var input = JsonDocument.Parse(File.ReadAllText(Path.Combine(_w.State, "judge-c1.json")));
        return (input.RootElement.GetProperty("diffStat").GetString() ?? string.Empty, input.RootElement.GetProperty("diff").GetString() ?? string.Empty);
    }

    private JsonElement Ok(params string[] args)
    {
        var (exit, output, error) = _w.Run(args);
        Assert.True(exit == 0, string.Create(CultureInfo.InvariantCulture, $"{string.Join(' ', args)} exited {exit}: {error}"));
        using var document = JsonDocument.Parse(output);
        return document.RootElement.Clone();
    }
}
