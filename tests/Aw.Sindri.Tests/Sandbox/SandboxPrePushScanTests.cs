using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Tests.Sandbox.Bubblewrap;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Sandbox;

/// <summary>
/// The agent-app pre-push hook scans what a push sends (issue 5377): a real 'git push' to a real bare remote through the hook the run-area preparer writes, with a fake sindri where the plan binds the
/// installed one. The push is refused unless that sindri ran and exited 0.
/// </summary>
[Lane(TestLane.Integration)]
[UnsupportedOSPlatform("windows")]
public sealed class SandboxPrePushScanTests : IDisposable
{
    private const string Namespace = "sindri/run-7";
    private const string RunBranch = "refs/heads/sindri/run-7/work";
    private const string Zeros = "0000000000000000000000000000000000000000";

    private readonly TempRunArea _area = new();

    public void Dispose() => _area.Dispose();

    private string Stamp => _area.Root + "/state/bin/cs/stamp-1";

    private string Remote => _area.Root + "/remote.git";

    private string Arguments => _area.Root + "/arguments";

    [Fact]
    public async Task A_finding_refuses_the_push_and_shows_what_the_scan_said()
    {
        using var repo = await Prepared();
        FakeSindri("echo 'SND-SCRUB-007 refused: abc f.txt:2' >&2", exit: 1);
        var head = await repo.Git("rev-parse", "HEAD");

        var (exit, _, error) = await Push(repo, RunBranch);

        Assert.True(exit != 0, "the push went through");
        Assert.Contains("SND-SCRUB-007 refused: abc f.txt:2", error, StringComparison.Ordinal);
        Assert.Equal(["scrub", "--pushed", $"{head}:{Zeros}"], await File.ReadAllLinesAsync(Arguments, TestContext.Current.CancellationToken));
        await AssertNotOnRemote(repo);
    }

    [Theory]
    [InlineData(false)]   // the plan binds a build folder that holds no sindri
    [InlineData(true)]    // the plan binds no build folder at all
    public async Task A_push_is_refused_when_there_is_no_sindri_to_scan_it(bool noMount)
    {
        using var repo = await Prepared(noMount);

        var (exit, _, error) = await Push(repo, RunBranch);

        Assert.True(exit != 0, "an unscanned push went through");
        Assert.Contains("secret scan", error, StringComparison.Ordinal);
        await AssertNotOnRemote(repo);
    }

    [Theory]
    [InlineData("scrub [--staged | --install-pre-commit]", true)]              // installed before the scan existed
    [InlineData("scrub [--staged | --pushed <sha>[:<remote sha>]...]", false)]   // knows the scan, but it failed for another reason
    public async Task A_sindri_too_old_for_the_scan_refuses_the_push_and_says_how_to_update_it(string help, bool tooOld)
    {
        using var repo = await Prepared();
        FakeSindri($"if [ \"$1\" = --help ]; then echo '{help}'; exit 0; fi\necho 'the scan did not run' >&2", exit: 2);

        var (exit, _, error) = await Push(repo, RunBranch);

        Assert.True(exit != 0, "an unscanned push went through");
        Assert.Contains("the scan did not run", error, StringComparison.Ordinal);
        Assert.Equal(tooOld, error.Contains($"the installed sindri ({Stamp}/sindri) is too old for 'scrub --pushed'. Run scripts/install-cs.sh", StringComparison.Ordinal));
        Assert.Equal(!tooOld, error.Contains("the secret scan did not pass", StringComparison.Ordinal));
        await AssertNotOnRemote(repo);
    }

    [Fact]
    public async Task A_push_is_refused_when_sindri_does_not_start()
    {
        using var repo = await Prepared();
        Directory.CreateDirectory(Stamp);
        await File.WriteAllTextAsync(Stamp + "/sindri", "#!/no/such/interpreter\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(Stamp + "/sindri", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var (exit, _, error) = await Push(repo, RunBranch);

        Assert.True(exit != 0, "an unscanned push went through");
        Assert.Contains("secret scan", error, StringComparison.Ordinal);
        await AssertNotOnRemote(repo);
    }

    [Fact]
    public async Task A_clean_scan_lets_the_push_through_and_a_second_push_names_what_the_remote_has()
    {
        using var repo = await Prepared();
        FakeSindri(":", exit: 0);
        var first = await repo.Git("rev-parse", "HEAD");
        var (exit, _, error) = await Push(repo, RunBranch);
        Assert.True(exit == 0, error);
        await Commit(repo);
        var second = await repo.Git("rev-parse", "HEAD");

        var (againExit, _, againError) = await Push(repo, RunBranch);

        Assert.True(againExit == 0, againError);
        Assert.True(File.Exists(Arguments), "the push was not scanned");
        Assert.Equal(["scrub", "--pushed", $"{second}:{first}"], await File.ReadAllLinesAsync(Arguments, TestContext.Current.CancellationToken));
        Assert.Equal(second, await repo.Git("--git-dir", Remote, "rev-parse", RunBranch));
    }

    [Fact]
    public async Task A_push_with_nothing_to_send_needs_no_scan()
    {
        using var repo = await Prepared();
        _ = await repo.Git([.. IsolatedGit.NoHooks, "push", "-q", Remote, "HEAD:" + RunBranch]);

        var (exit, _, error) = await Push(repo, RunBranch);

        Assert.True(exit == 0, error);
    }

    [Fact]
    public async Task Another_branch_is_refused_by_the_branch_rule_before_any_scan()
    {
        using var repo = await Prepared();
        FakeSindri(":", exit: 0);

        var (exit, _, error) = await Push(repo, "refs/heads/main");

        Assert.True(exit != 0, "a push to main went through");
        Assert.Contains("only the run branch refs/heads/" + Namespace + " can be pushed", error, StringComparison.Ordinal);
        Assert.False(File.Exists(Arguments), "the scan ran for a push the branch rule refuses");
    }

    // A repo with one commit, an empty bare remote, and the run area the agent-app plan prepares; no sindri yet.
    private async Task<TempGitRepo> Prepared(bool noMount = false)
    {
        var repo = await TempGitRepo.Create();
        _ = await repo.Git([.. IsolatedGit.Init("--bare"), Remote]);
        var mounts = noMount ? _area.Plan.Mounts : [.. _area.Plan.Mounts, new PlanMount(Stamp, PlanMountKind.ReadOnly, Reason: "test")];
        Assert.Null(RunAreaPreparer.Prepare(_area.Plan with { Github = GithubCredentials.AgentApp, RunNamespace = Namespace, Mounts = mounts }));
        WarmUpHook();
        return repo;
    }

    // why: git starts the hook itself and has no retry for 'text file busy', so the fresh hook is started here until it runs once, on an empty push.
    private void WarmUpHook()
    {
        var start = new ProcessStartInfo(_area.Root + "/area/githooks/pre-push") { RedirectStandardInput = true, UseShellExecute = false };
        using var process = ExecutableScript.StartWhenNotBusy(start);
        process.StandardInput.Close();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private void FakeSindri(string body, int exit)
    {
        Directory.CreateDirectory(Stamp);
        _ = ExecutableScript.Write(Stamp + "/sindri", $"printf '%s\\n' \"$@\" > '{Arguments}'\n{body}\nexit {exit.ToString(CultureInfo.InvariantCulture)}\n");
    }

    private Task<(int Exit, string Output, string Error)> Push(TempGitRepo repo, string remoteRef) =>
        repo.Run("-c", "core.hooksPath=" + _area.Root + "/area/githooks", "push", Remote, "HEAD:" + remoteRef);

    private async Task AssertNotOnRemote(TempGitRepo repo) =>
        Assert.Equal(string.Empty, await repo.Git("--git-dir", Remote, "for-each-ref"));

    private static async Task Commit(TempGitRepo repo) =>
        _ = await repo.Git([.. IsolatedGit.NoHooks, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "more"]);
}
