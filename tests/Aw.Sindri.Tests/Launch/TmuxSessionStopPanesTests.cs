using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>What Stop collects and when it ends it, on a made-up tmux and a made-up process table.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxSessionStopPanesTests : IDisposable
{
    private readonly PrivateTmux _tmux = new();

    public void Dispose() => _tmux.Dispose();

    [Fact]
    public async Task A_live_panes_process_is_ended()
    {
        var processes = Processes();

        _ = await Host("0 4242", processes).Stop(new HostRef(HostKind.Tmux, "snd-x"), CancellationToken.None);

        Expect.Sequence([4242], processes.Signalled);
    }

    [Fact]
    public async Task A_dead_panes_process_id_is_never_signalled()
    {
        var processes = Processes();

        _ = await Host("1 4242", processes).Stop(new HostRef(HostKind.Tmux, "snd-x"), CancellationToken.None);

        Assert.Empty(processes.Sent);
    }

    [Fact]
    public async Task A_stop_cancelled_at_kill_session_still_ends_what_it_collected()
    {
        using var caller = new CancellationTokenSource();
        var processes = Processes();
        processes.OnRead = caller.Cancel;
        var host = Host("0 4242", processes);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await host.Stop(new HostRef(HostKind.Tmux, "snd-x"), caller.Token));

        Expect.Sequence([4242], processes.Signalled);
    }

    private static FakeSessionProcesses Processes() => new([new SessionProcess(4242, 1, 100)]) { EndsOnSignal = true };

    private TmuxSessionHost Host(string pane, FakeSessionProcesses processes)
    {
        var path = Path.Combine(_tmux.Scratch, "made-up-tmux");
        _ = ExecutableScript.Write(path, $"case \"$*\" in\n  *list-panes*) echo '{pane}' ;;\nesac\nexit 0\n");
        return new TmuxSessionHost(new TmuxHostOptions(path, "sindri-launch"), processes: processes);
    }
}
