using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Workflow.Effects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// A 'run_agent' launch with 'sandbox.mode: off': the real <see cref="Launcher"/>, the product's mode lookup, a private tmux server, real git worktrees and
/// a scratch remote on disk, with a shell script in the agent's place. It commits, pushes its own branch, is refused a push to main, is stopped and resumed.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class SandboxOffProofTests : IDisposable
{
    private readonly PrivateTmux _tmux = new();
    private readonly string _scratch = Directory.CreateTempSubdirectory("aw-sandbox-off-").FullName;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakeSandboxLaunch _sandbox = new() { Refuse = SindriErrors.LaunchSandboxUnavailable.With("the sandbox step ran") };
    private TempGitRepo? _repo;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _tmux.Dispose();
        _repo?.Dispose();
        Directory.Delete(_scratch, recursive: true);
    }

    [Theory]
    [InlineData(SandboxMode.Off, null)]
    [InlineData(SandboxMode.Enforce, SandboxMode.Off)]
    public async Task With_the_sandbox_off_the_agent_commits_pushes_its_branch_is_refused_main_and_resumes(SandboxMode global, SandboxMode? perRepo)
    {
        var (launcher, request) = await Rig(global, perRepo);
        var mainBefore = await _repo!.Git("ls-remote", "origin", "refs/heads/main");

        var started = Assert.IsType<StartedLaunch>(await launcher.Launch(request, Token));
        var run = await Report(request.Launch);

        Assert.Null(started.Sandbox);
        Assert.Empty(_sandbox.Prepared);
        Assert.Equal(request.Worktree, run["cwd"]);
        Assert.Equal("0", run["own"]);
        Assert.NotEqual("0", run["main"], StringComparer.Ordinal);
        Assert.Equal(run["head"], (await _repo.Git("ls-remote", "origin", "refs/heads/" + run["branch"])).Split('\t')[0]);
        Assert.Equal(mainBefore, await _repo.Git("ls-remote", "origin", "refs/heads/main"));

        // a relaunch of the live launch stays on the session it has: the same process, not a new one
        var pid = PanePid(started);
        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(request, Token));
        Assert.Equal(pid, PanePid(started));

        Assert.True((await launcher.Stop(request.Launch, Token)).IsSuccess);
        Assert.False(_tmux.HasSession(started.Host.Name));

        var resume = request with { Launch = LaunchId.From("LCH-" + new string('b', 32)), Mode = LaunchMode.Resume, Resume = SessionId.From(started.ChosenSession!) };
        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(resume, Token));
        var again = await Report(resume.Launch);

        Assert.Contains("--resume " + started.ChosenSession, again["args"], StringComparison.Ordinal);
        Assert.Equal(request.Worktree, again["cwd"]);
        Assert.Equal(run["head"], again["before"]);   // the first launch's commit is still there
        Assert.True((await launcher.Stop(resume.Launch, Token)).IsSuccess);
    }

    [Fact]
    public async Task A_repos_own_pre_push_hook_is_left_as_it_is_and_the_push_guard_is_not_added()
    {
        var (launcher, request) = await Rig(SandboxMode.Off, perRepo: null);
        var hooks = Directory.CreateDirectory(Path.Combine(_repo!.Path, ".git", "hooks")).FullName;
        var hook = ExecutableScript.Write(Path.Combine(hooks, "pre-push"), "exit 0\n");
        var own = await File.ReadAllTextAsync(hook, Token);

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(request, Token));
        var run = await Report(request.Launch);

        Assert.Equal(own, await File.ReadAllTextAsync(hook, Token));
        Assert.Equal("0", run["main"]);   // only the repo's own hook ran, and it lets main through
        Assert.Equal(run["head"], (await _repo.Git("ls-remote", "origin", "refs/heads/main")).Split('\t')[0]);
        Assert.True((await launcher.Stop(request.Launch, Token)).IsSuccess);
    }

    private string PanePid(StartedLaunch started) =>
        PrivateTmux.Tmux(_tmux.TmuxTmpDir, _tmux.Socket, "display-message", "-p", "-t", started.Host.Name, "#{pane_pid}")?.Trim() is { Length: > 0 } pid
            ? pid
            : throw new InvalidOperationException("no pane for " + started.Host.Name);

    [Fact]
    public async Task A_repo_set_to_enforce_stays_sandboxed_while_the_global_mode_is_off()
    {
        var (launcher, request) = await Rig(SandboxMode.Off, SandboxMode.Enforce);

        var failed = Assert.IsType<FailedLaunch>(await launcher.Launch(request, Token));

        Assert.Equal(SindriErrors.LaunchSandboxUnavailable.Code, failed.Error.Code);
        _ = Assert.Single(_sandbox.Prepared);
    }

    private async Task<(Launcher Launcher, LaunchRequest Request)> Rig(SandboxMode global, SandboxMode? perRepo)
    {
        _repo = await TempGitRepo.Create();
        var remote = Path.Combine(_scratch, "remote.git");
        _ = await _repo.Git("init", "-q", "--bare", "-b", "main", remote);
        _ = await _repo.Git("remote", "add", "origin", remote);
        _ = await _repo.Git([.. IsolatedGit.NoHooks, "push", "-q", "origin", "main"]);
        _ = await _repo.Git("config", "core.hooksPath", Path.Combine(_repo.Path, ".git", "hooks"));

        var settings = new SandboxSettings(
            Mode: global,
            Repos: perRepo is { } mode ? new Dictionary<string, SandboxRepoSettings>(StringComparer.Ordinal) { ["web"] = new(Mode: mode) } : null);
        var profile = new LoadedProfile(new SindriProfile(1, "tester", Repos: [new RepoEntry("web", _repo.Path)], Sandbox: settings), ProfileHash.From(new string('a', 64)), "test");
        var services = new ServiceCollection().AddSingleton<IApprovedProfile>(new Approved(profile)).BuildServiceProvider();

        var sindriHome = Path.Combine(_scratch, "sindri-home");
        var options = new LauncherOptions(Path.Combine(_scratch, "launcher")) { SindriHome = sindriHome, SindriExecutable = Script("sindri-wrap", "while [ \"$1\" != -- ]; do shift; done; shift; exec \"$@\"\n") };
        var agent = AgentEntries.ClaudeCode with { Bin = Script("claude", Agent()) };
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([agent]), _ => new TmuxSessionHost(_tmux.Options), new FakeTerminalViewer(), options, _clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            Sandbox = _sandbox,
            SandboxModeFor = LauncherServiceCollectionExtensions.SandboxModeFor(services),
        });

        var address = NodeRunAddress.Of(WorkflowRunId.From("fix@1:1"), NodeId.From("work"));
        var config = new RunAgentConfig("web", ReadOnlyRepos: [], Agent: null, "fix it", new Dictionary<string, string>(StringComparer.Ordinal), TimeSpan.FromHours(1), Connections: [], Wall: null);
        var target = new AgentStepTarget(A.LaunchRequest().Build().Item, agent.Id, _repo.Path, RepoName.From("web"));
        return (launcher, RunAgentLaunches.RequestFor(address, target, config, "fix it", ["github"]));
    }

    // The stand-in: it reports to <scratch>/report.<launch>, commits once, tries both pushes, then waits like a real agent at its prompt.
    private string Agent()
    {
        var bin = Path.Combine(_scratch, "bin");
        _ = Directory.CreateDirectory(bin);
        _ = ExecutableScript.Write(Path.Combine(bin, "sindri"), "exit 0\n");   // the pre-push hook's secret scan
        string[] lines =
        [
            $"export PATH='{bin}':\"$PATH\" GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1",
            $"out='{_scratch}'/report.$AW_SINDRI_LAUNCH",
            $"echo \"$AW_SINDRI_LAUNCH\" >> '{_scratch}'/starts",
            "branch=$(git branch --show-current)",
            "{ echo \"args=$*\"; echo \"cwd=$(pwd)\"; echo \"branch=$branch\"; echo \"before=$(git rev-parse HEAD)\"; } > \"$out.part\"",
            "echo \"$AW_SINDRI_LAUNCH\" >> made.txt",
            "git add made.txt",
            "git -c user.name=agent -c user.email=agent@example.invalid commit -q -m made",
            "echo \"head=$(git rev-parse HEAD)\" >> \"$out.part\"",
            "git push -q origin \"HEAD:refs/heads/$branch\"; echo \"own=$?\" >> \"$out.part\"",
            "git push -q origin HEAD:refs/heads/main; echo \"main=$?\" >> \"$out.part\"",
            "mv \"$out.part\" \"$out\"",
            "exec sleep 120",
        ];
        return string.Join('\n', lines) + "\n";
    }

    private string Script(string name, string body) => ExecutableScript.Write(Path.Combine(_scratch, name), body);

    private async Task<Dictionary<string, string>> Report(LaunchId launch)
    {
        var path = Path.Combine(_scratch, "report." + launch.Value);
        for (var tries = 0; !File.Exists(path) && tries < 2400; tries++)   // 120 s: a busy computer is slow to commit and push
        {
            await Task.Delay(50, Token);
        }

        Assert.True(File.Exists(path), "the stand-in agent wrote no report within 120 s: " + path);

        return (await File.ReadAllLinesAsync(path, Token)).Select(static l => l.Split('=', 2)).ToDictionary(static p => p[0], static p => p[1], StringComparer.Ordinal);
    }

    private sealed class Approved(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }
}
