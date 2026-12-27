using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Views;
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

    // why: only a conversation that never had a turn keeps a message from bringing its agent back
    [Fact]
    public async Task A_kept_message_brings_back_an_agent_that_worked_and_ended_as_idle_once()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        await w.Keep(Second, asked.Launch);

        for (var pass = 0; pass < 3; pass++)
        {
            Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
            w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var requests = await Requests(w);
        Assert.Equal(2, requests.Count);
        Assert.Equal(asked.Launch, requests[1].Resumes);
    }

    [Fact]
    public async Task A_message_of_a_silent_first_start_goes_with_the_start_the_person_asks_for_once()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: Typed), Token);
        var asked = Assert.Single(await Requests(w));
        _ = first.Transcripts.Without(EndedConversation);
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        w.Slice.Clock.Advance(TimeSpan.FromHours(1));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        _ = Assert.Single(await Requests(w));
        var waiting = Assert.Single((await first.Seat()).Value.Waiting);
        Assert.Contains("Send a message or press Resume", waiting.Note, StringComparison.Ordinal);

        var told = await first.Waker().Handle(Wake(Second, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var again = (await Requests(w))[^1];
        Assert.Null(again.Resumes);
        Assert.Contains(First, again.Carries ?? [], StringComparer.Ordinal);
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = again.Launch, Item = again.Item, Ended = null, SessionId = SessionId.From(Third), Sequence = 2 });
        _ = w.Files.Reporting.Add(again.Launch);
        w.Files.EndTurn(again.Launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal(2, (await Requests(w)).Count);
        Assert.Empty(w.Terminal.Sent);
        Assert.Equal(CardWakeState.Delivered, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    // why: the step takes the card of an idle agent although a message waits, and the message waits for the run: neither may wait for the other
    [Fact]
    public async Task A_step_gets_the_card_of_an_idle_agent_and_the_waiting_message_goes_to_its_conversation_after_the_run()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        await w.Keep(Second, asked.Launch);
        var seat = await StepSeat(w, first, new FakeLauncher());
        RunOpen(w, first, seat.Run);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var beforeTheScan = await seat.Claim();
        first.Scan(there: null);
        var claimed = await seat.Claim();
        _ = Assert.Single(await Requests(w));

        first.Views.Runs.Clear();
        for (var pass = 0; pass < 3; pass++)
        {
            w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
            Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        }

        var requests = await Requests(w);
        Assert.Equal(CardWaits.Unknown, beforeTheScan);   // why: an idle end is no proof; the next scan is
        Assert.Null(claimed);
        Assert.Equal(2, requests.Count);
        Assert.Equal(asked.Launch, requests[1].Resumes);
    }
}
