using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>An agent that ended as idle and left no conversation to resume: the card gets a new one, and the old process ends first (issue 6752).</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task An_idle_agent_with_no_conversation_is_stopped_before_a_new_one_starts()
    {
        using var tmux = new PrivateTmux();
        var host = new TmuxSessionHost(tmux.Options);
        var options = new LauncherOptions(Path.Combine(_home.Path, "launcher"));
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => host, new FakeTerminalViewer(), options, new FakeTimeProvider(KnownInstants.Epoch)));
        var w = await World.Start(_home.Path) with { Real = (launcher, host) };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));
        var session = new HostSession(LaunchSessionName.For(asked.Launch), _home.Path, ["sleep", "600"], new Dictionary<string, string>(StringComparer.Ordinal));
        var started = await host.Start(session, TimeSpan.FromSeconds(10), Token);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : null);
        var pane = PrivateTmux.Tmux(tmux.TmuxTmpDir, tmux.Socket, "list-panes", "-t", "=" + session.Name + ":", "-F", "#{pane_pid}");
        var pid = int.Parse(pane!.Trim(), CultureInfo.InvariantCulture);
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item, SessionId = null });

        var told = await waker.Handle(Wake(Second), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(2, (await Requests(w)).Count);
        Assert.False(Directory.Exists("/proc/" + pid.ToString(CultureInfo.InvariantCulture)), "the old process still runs beside the new agent");
    }

    [Fact]
    public async Task No_new_agent_starts_beside_an_idle_one_that_a_terminal_has_open()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First), Token);
        var asked = Assert.Single(await Requests(w));
        var session = new HostSession(LaunchSessionName.For(asked.Launch), _home.Path, ["sleep", "600"], new Dictionary<string, string>(StringComparer.Ordinal));
        w.Host.AttachClient((await w.Host.Start(session, TimeSpan.FromSeconds(1), Token)).Value);
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item, SessionId = null });

        var refused = await waker.Handle(Wake(Second), Token);

        Assert.Equal("SND-WAKE-001", refused.Error.Code);
        _ = Assert.Single(await Requests(w));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(Second, Token)).Value!.State);
    }
}
