using System.Text.Json;
using Aw.Kernel.Testing;

namespace Aw.BugFix.Tests.Cli;

/// <summary>recover: a tested candidate whose frozen test environment is gone is proven again, red and fix, in the new one.</summary>
[Lane(TestLane.Integration)]
public sealed class RecoverTests : IDisposable
{
    private readonly CliWorkspace _w = new();
    private readonly Dictionary<string, string> _moved = new(StringComparer.Ordinal)
    {
        ["PATH"] = $"{Environment.GetEnvironmentVariable("PATH")}{Path.PathSeparator}/aw-moved-sentinel",
    };

    public void Dispose() => _w.Dispose();

    private string Recovered => _w.State + "-recovered";

    [Fact]
    public void Recover_proves_the_red_and_the_fix_under_the_new_environment_and_leaves_the_old_run_alone()
    {
        var (red, fix) = Candidate();
        var run = Field(Ok(_moved, "run-test", "--state", _w.State, "--check", "tests/bug.test.sh", "--cwd", fix, "--", "bash", "tests/bug.test.sh"), "evidence");
        var refused = Refused(_moved, "AW-BUGFIX-014", "record-run", "c1", "--state", _w.State, "--evidence", run.GetString()!); // why: run-test always prints its evidence path.
        Assert.Contains("PATH", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("aw-moved-sentinel", refused, StringComparison.Ordinal);
        _ = Refused(_moved, "AW-BUGFIX-005", "judge", "c1", "--state", _w.State);
        var before = _w.StateSha;

        var recovered = Ok(_moved, Recover(red, fix));

        Assert.Equal("PATH", string.Join(',', recovered.GetProperty("changed").EnumerateArray().Select(static e => e.GetString())));
        Assert.DoesNotContain("aw-moved-sentinel", recovered.GetRawText(), StringComparison.Ordinal);
        Assert.StartsWith("judge c1", recovered.GetProperty("next").GetString(), StringComparison.Ordinal);
        Assert.Equal(before, _w.StateSha);
        var status = Ok(_moved, "status", "--state", Recovered);
        Assert.Equal("evaluate", status.GetProperty("phase").GetString());
        Assert.Equal(Git(fix, "rev-parse", "HEAD"), status.GetProperty("candidates")[0].GetProperty("commit").GetString());
        Assert.True(status.GetProperty("candidates")[0].GetProperty("run").GetProperty("passed").GetBoolean());
        Assert.Equal(JsonValueKind.Null, status.GetProperty("candidates")[0].GetProperty("verdict").ValueKind);
        Assert.Contains(Recovered, Ok(_moved, "resume", "--state", _w.State).GetProperty("next").GetString(), StringComparison.Ordinal);
        _ = Refused(_moved, "AW-BUGFIX-026", "recover", "--state", _w.State + "-again", "--from", _w.State, "--candidate", "c1", "--baseline-cwd", red, "--cwd", fix);
        _ = Refused(_moved, "AW-BUGFIX-026", "run-test", "--state", _w.State, "--check", "tests/bug.test.sh", "--cwd", fix, "--", "bash", "tests/bug.test.sh");
        _ = Refused(_moved, "AW-BUGFIX-026", "record-run", "c1", "--state", _w.State, "--evidence", run.GetString()!); // why: run-test always prints its evidence path.
        _ = Refused(_moved, "AW-BUGFIX-026", "start-attempt", "--state", _w.State, "--mode", "B");
        _ = Refused(_moved, "AW-BUGFIX-026", "record-candidate", "--state", _w.State, "--branch", "bugfix-eng-1-a1", "--cwd", fix);
        _ = Refused(_moved, "AW-BUGFIX-026", "run-ui", "--state", _w.State, "--check", "tests/bug.test.sh");
        _ = Refused(_moved, "AW-BUGFIX-026", "judge", "c1", "--state", _w.State);
        _ = Refused(_moved, "AW-BUGFIX-026", "advance", "report", "--state", _w.State, "--unresolved");
    }

    [Fact]
    public void Recover_is_refused_when_nothing_changed_so_record_run_stays_the_way()
    {
        var (red, fix) = Candidate();

        _ = Refused(Same, "AW-BUGFIX-026", Recover(red, fix));
        Assert.False(File.Exists(Path.Combine(Recovered, "state.json")));
    }

    [Fact]
    public void Recover_refuses_a_wrong_base_and_a_checkout_that_is_not_the_candidate()
    {
        var (red, fix) = Candidate();

        _ = Refused(_moved, "AW-BUGFIX-026", Recover(fix, fix));
        _ = Refused(_moved, "AW-BUGFIX-026", Recover(red, red));
    }

    [Fact]
    public void Recover_refuses_a_changed_regression()
    {
        var (red, fix) = Candidate();
        File.WriteAllText(Path.Combine(fix, "tests", "bug.test.sh"), "exit 0\n");

        _ = Refused(_moved, "AW-BUGFIX-020", Recover(red, fix));

        _ = Git(fix, "commit", "-q", "-am", "weaken");
        _ = Refused(_moved, "AW-BUGFIX-026", Recover(red, fix));
        Assert.False(File.Exists(Path.Combine(Recovered, "state.json")));
    }

    [Fact]
    public void A_passing_fix_is_not_enough_when_the_red_no_longer_fails_the_same_way()
    {
        // The check passes everywhere once PATH carries the sentinel, so the red proves nothing there.
        var (red, fix) = Candidate("echo checking\ncase \"$PATH\" in *aw-moved-sentinel*) exit 0 ;; esac\ngrep -q keep src/app.txt\n");

        _ = Refused(_moved, "AW-BUGFIX-007", Recover(red, fix));
        Assert.False(File.Exists(Path.Combine(Recovered, "state.json")));
    }

    [Fact]
    public void A_red_that_fails_with_another_exit_code_is_refused()
    {
        var (red, fix) = Candidate("echo checking\ncase \"$PATH\" in *aw-moved-sentinel*) grep -q keep src/app.txt || exit 7 ;; esac\ngrep -q keep src/app.txt\n");

        _ = Refused(_moved, "AW-BUGFIX-026", Recover(red, fix));
    }

    [Fact]
    public void A_red_with_the_same_exit_code_and_another_message_is_refused()
    {
        var (red, fix) = Candidate("echo checking\ngrep -q keep src/app.txt && exit 0\ncase \"$PATH\" in *aw-moved-sentinel*) echo \"Error: Cannot find module 'left-pad'\"; exit 1 ;; esac\necho \"expected the cookie to be kept\"\nexit 1\n");

        var refused = Refused(_moved, "AW-BUGFIX-026", Recover(red, fix));

        Assert.Contains("other output", refused, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(Recovered, "state.json")));
    }

    [Fact]
    public void A_missing_old_log_is_refused()
    {
        var (red, fix) = Candidate();
        foreach (var log in Directory.EnumerateFiles(Path.Combine(_w.State, "runs"), "*.log"))
        {
            File.Delete(log);
        }

        _ = Refused(_moved, "AW-BUGFIX-026", Recover(red, fix));
    }

    [Fact]
    public void A_candidate_that_fails_in_the_new_environment_is_not_recovered()
    {
        var (red, fix) = Candidate("echo checking\ncase \"$PATH\" in *aw-moved-sentinel*) exit 1 ;; esac\ngrep -q keep src/app.txt\n");

        _ = Refused(_moved, "AW-BUGFIX-026", Recover(red, fix));
        Assert.False(File.Exists(Path.Combine(Recovered, "state.json")));
    }

    private static Dictionary<string, string> Same => new(StringComparer.Ordinal);

    private string[] Recover(string red, string fix) =>
        ["recover", "--state", Recovered, "--from", _w.State, "--candidate", "c1", "--baseline-cwd", red, "--cwd", fix];

    // A bug fix with candidate c1 recorded and no run: the point where a lost session is resumed. Returns a checkout at
    // the baseline and the candidate's worktree.
    private (string Red, string Fix) Candidate(string? check = null)
    {
        if (check is not null)
        {
            File.WriteAllText(Path.Combine(_w.Repo, "tests", "bug.test.sh"), check);
            _ = Git(_w.Repo, "commit", "-q", "-am", "check");
        }

        _ = Ok(Same, "init", "--state", _w.State, "--ticket", _w.Ticket);
        _ = Ok(Same, "advance", "investigate", "--state", _w.State, "--evidence", _w.Handoff);
        var baseline = Field(Ok(Same, "run-test", "--state", _w.State, "--check", "tests/bug.test.sh", "--", "bash", "tests/bug.test.sh"), "evidence");
        _ = Ok(Same, "advance", "reproduce", "--state", _w.State, "--evidence", baseline.GetString()!, "--check", "tests/bug.test.sh"); // why: run-test always prints its evidence path.
        _ = Ok(Same, "start-attempt", "--state", _w.State, "--mode", "A");
        var fix = _w.Fix("bugfix-eng-1-a1");
        _ = Ok(Same, "record-candidate", "--state", _w.State, "--branch", "bugfix-eng-1-a1", "--cwd", fix);
        var red = Path.Combine(_w.Root, "red");
        _ = Git(_w.Repo, "worktree", "add", "-q", "--detach", red, "HEAD");
        return (red, fix);
    }

    private JsonElement Ok(Dictionary<string, string> environment, params string[] args)
    {
        var (exit, output, error) = _w.RunWith(environment, args);
        Assert.True(exit == 0, $"{string.Join(' ', args)}: {error}");
        using var document = JsonDocument.Parse(output);
        return document.RootElement.Clone();
    }

    private string Refused(Dictionary<string, string> environment, string code, params string[] args)
    {
        var (exit, output, error) = _w.RunWith(environment, args);
        Assert.Equal((3, ""), (exit, output));
        Assert.EndsWith($"({code})", error.TrimEnd(), StringComparison.Ordinal);
        return error;
    }

    private static JsonElement Field(JsonElement element, string name) => element.GetProperty(name);

    private static string Git(string directory, params string[] args) => Contracts.TempDirectory.Git(directory, args);
}
