using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Locks;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Ending a session ends what its agent started (issue 6289), on a real private tmux server with real processes. Every process here ends by itself.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxSessionStopProcessTests : IDisposable
{
    // why: a command of its own group and session that ignores the hang-up, as an agent's tool starts its commands; it ends by itself after 60 s
    private const string Detached = "use POSIX qw(setsid); setsid(); $SIG{HUP} = q(IGNORE); $SIG{TERM} = q(IGNORE) if $ARGV[1] eq q(deaf); open(F, q(>), qq($ARGV[0].tmp)); print F $$; close(F); rename(qq($ARGV[0].tmp), $ARGV[0]); exec { q(sleep) } q(/made/up/VBCSCompiler), 60 if $ARGV[1] eq q(server); sleep 60";
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(15);
    private readonly PrivateTmux _tmux = new();

    public void Dispose() => _tmux.Dispose();

    [Theory]
    [InlineData("polite")]
    [InlineData("deaf")]
    public async Task Stop_ends_a_command_that_left_the_panes_process_group(string manners)
    {
        var (host, session, pid) = await StartWith("snd-tree-" + manners, manners);

        var stopped = await host.Stop(session, CancellationToken.None);

        Expect.True(stopped.IsSuccess);
        Expect.True(await IsGone(pid));
    }

    [Fact]
    public async Task Stop_leaves_a_shared_compiler_server_running()
    {
        var (host, session, pid) = await StartWith("snd-shared", "server");
        await Task.Delay(500, TestContext.Current.CancellationToken);   // the pid is written just before the program takes the server's name

        _ = await host.Stop(session, CancellationToken.None);

        Expect.True(IsRunning(pid));
    }

    [Fact]
    public async Task Stop_leaves_the_processes_of_another_session_running()
    {
        var (host, ended, _) = await StartWith("snd-ended", "polite");
        var (_, _, other) = await StartWith("snd-kept", "polite");

        _ = await host.Stop(ended, CancellationToken.None);

        Expect.True(IsRunning(other));
    }

    private async Task<(TmuxSessionHost Host, HostRef Session, int Pid)> StartWith(string name, string manners)
    {
        var pidFile = Path.Combine(_tmux.Scratch, name + ".pid");
        var script = $"perl -e '{Detached}' '{pidFile}' {manners} >/dev/null 2>&1 & sleep 60";
        var host = new TmuxSessionHost(_tmux.Options);
        var started = await host.Start(new HostSession(name, _tmux.Scratch, ["sh", "-c", script], new Dictionary<string, string>(StringComparer.Ordinal)), _deadline, CancellationToken.None);
        Expect.True(started.IsSuccess);
        return (host, started.Value, await PidIn(pidFile));
    }

    private static async Task<int> PidIn(string path)
    {
        for (var i = 0; i < 200 && !File.Exists(path); i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        return int.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    private static bool IsRunning(int pid) => Libc.Signal(pid, 0) == 0;

    // why: a process that was just ended stays until its new parent reaps it
    private static async Task<bool> IsGone(int pid)
    {
        for (var i = 0; i < 100 && IsRunning(pid); i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        return !IsRunning(pid);
    }
}
