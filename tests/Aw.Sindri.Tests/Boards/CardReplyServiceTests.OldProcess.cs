using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A wake of an agent that ended as idle, on a real tmux: the end only records, so the old process runs until the wake ends it (issue 6752).</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task The_process_of_an_idle_agent_is_gone_before_it_is_resumed()
    {
        using var tmux = new PrivateTmux();
        var host = new TmuxSessionHost(tmux.Options);
        var options = new LauncherOptions(Path.Combine(_home.Path, "launcher"));
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => host, new FakeTerminalViewer(), options, new FakeTimeProvider(KnownInstants.Epoch)));
        var session = new HostSession(LaunchSessionName.For(_launch), _home.Path, ["sleep", "600"], new Dictionary<string, string>(StringComparer.Ordinal));
        var started = await host.Start(session, TimeSpan.FromSeconds(10), Token);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : null);
        var listed = PrivateTmux.Tmux(tmux.TmuxTmpDir, tmux.Socket, "list-panes", "-t", "=" + session.Name + ":", "-F", "#{pane_pid}");
        var pid = int.Parse(listed!.Trim(), CultureInfo.InvariantCulture);
        var w = await World.Start(_home.Path) with { Real = (launcher, host) };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await Waker(w, new Launches(Ended(SessionEndReason.Idle))).Handle(Wake(First), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.False(Directory.Exists("/proc/" + pid.ToString(CultureInfo.InvariantCulture)), "the old process still runs");
    }
}
