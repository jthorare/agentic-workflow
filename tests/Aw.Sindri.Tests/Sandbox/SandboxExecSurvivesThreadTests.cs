using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Tests.Sandbox.Bubblewrap;

namespace Aw.Sindri.Tests.Sandbox;

/// <summary>
/// #1684: 'sandbox exec' runs 'systemd-run … bwrap --die-with-parent', and PR_SET_PDEATHSIG fires when the thread that forked exits. In the CLI that is a pool thread
/// that retires after about 20 s idle, so the command was killed (exit 137). The real exec path, a real bubblewrap and a real user scope, started from a thread that
/// exits at once.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class SandboxExecSurvivesThreadTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Exec_command_survives_the_thread_that_started_it()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the bubblewrap sandbox is Linux-only");
        Assert.SkipUnless(BubblewrapBox.Unavailable is null, BubblewrapBox.Unavailable ?? string.Empty);
        var processes = new SandboxProcesses();
        Assert.SkipUnless(processes.Run("socat", ["-V"], TimeSpan.FromSeconds(10)).Succeeded, "socat is not installed (the exec's egress needs it)");
        var scope = processes.Run("systemd-run", ["--user", "--scope", "--quiet", "true"], TimeSpan.FromSeconds(15));
        Assert.SkipUnless(scope.Succeeded, "systemd-run --user cannot make a scope here: " + scope.Error.Trim());
        using var area = new TempRunArea();
        using var sockets = new SocketRoot();
        var plan = area.Plan with { Network = area.Plan.Network with { NetDir = sockets.NetDir } };
        var network = new SystemEgressNetwork();
        var exec = new SandboxExec(
            BubblewrapBox.Create(), new InlineCap(), new EgressService(network, network, Environment.GetEnvironmentVariable, Path.Combine(area.Root, "egress")),
            new NoApprovedProfile(), new BoxFacts(8L << 30, 4), new ExecPlatform(ExecScope.Linux("systemd-run")), () => Path.Combine(area.Root, "launches"));

        // Everything before Process.Start completes synchronously (InlineCap, NoApprovedProfile), so Run forks on this thread and returns the pending wait.
        Task<Result<int>>? running = null;
        var starter = new Thread(() =>
        {
            running = exec.Run(plan, ["sh", "-c", "sleep 4; exit 0"], CancellationToken.None);
            RealTime.Sleep(TimeSpan.FromMilliseconds(1500));   // why: bwrap sets PR_SET_PDEATHSIG only after systemd-run has made the scope; a thread that dies earlier just gets the child reparented and nothing fires
        });
        starter.Start();
        starter.Join();   // the forking thread is gone while the command still has about 2.5 s to run

        var result = await running!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(0, result.Value);
    }

    /// <summary>A short socket directory of this test, really made by the exec: the shared request names one user's /run/user directory, which another user can't open. In /tmp as in the product, because a unix socket path holds about 100 characters.</summary>
    private sealed class SocketRoot : IDisposable
    {
        private readonly string _root = Path.Combine("/tmp", "aw-exec-" + RealTime.NewGuid().ToString("N")[..8]);

        internal string NetDir => Path.Combine(_root, "net");   // the exec makes its own directory beside this one

        public void Dispose()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
    }

    private sealed class InlineCap : ISessionCap
    {
        public Task<Result<T>> Start<T>(int cap, Func<CancellationToken, Task<Result<T>>> start, CancellationToken cancellationToken) => start(cancellationToken);
    }

    private sealed class NoApprovedProfile : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<LoadedProfile?>(value: null));
    }
}
