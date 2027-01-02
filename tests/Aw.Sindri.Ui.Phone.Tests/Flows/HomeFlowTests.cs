using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class HomeFlowTests
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));

    [Fact]
    public void A_dropped_link_dims_the_tabs_and_comes_back_by_itself() => Flow(async home =>
    {
        home.Tab = "Needs You";
        _rig.Transport.Drop();
        await _rig.Until(() => !home.IsLive);
        Assert.Equal(("Reconnecting to studio-mac…", false), (home.Banner, home.CanRetry));
        await _rig.Until(() => home.IsLive, clock: true);
        Assert.Null(home.Banner);
        Assert.Same(home, _rig.App.Screen);
        Assert.Equal("Needs You", home.Title);
    });

    [Fact]
    public void A_link_that_stays_away_gives_the_reason_and_retry()
    {
        _rig.KeepTrying = false;   // why: the app's own link gives up only when the phone can't use its key
        Flow(async home =>
        {
            _rig.Machine.Reachable = false;
            _rig.Transport.Drop();
            await _rig.Until(() => home.CanRetry, clock: true);
            Assert.StartsWith("Lost the connection", home.Banner, StringComparison.Ordinal);
            Assert.Same(home, _rig.App.Screen);
            _rig.Machine.Reachable = true;
            await home.Retry.Run();
            await _rig.Until(() => home.IsLive);
        });
    }

    // Removing the phone on the computer ends the event stream, and the next read is refused. That is noticed before any probe on a timer is due.
    [Fact]
    public void A_removed_phone_shows_access_ended_at_once_and_keeps_nothing_it_had_read()
    {
        var stream = HoldTheStream();
        Flow(async home =>
        {
            await _rig.Until(() => _rig.Sindri.Calls.Contains("GET /sindri/events"));
            var from = _rig.Clock.GetUtcNow();
            _rig.Http.RevokeAll();
            _rig.Sindri.Refuses = true;
            stream.SetResult();
            var ended = await _rig.Until<FailureViewModel>(clock: true);
            Assert.True(_rig.Clock.GetUtcNow() - from < LinkRules.ProbeEvery);
            Assert.Equal("This phone's access ended", ended.Title);

            await ended.Buttons[0].Tap.Run();

            Assert.NotSame(home, await _rig.Until<HomeViewModel>());
        });
    }

    // A restart of Sindri ends the stream too. Nothing was refused, so nothing is asked of the link.
    [Fact]
    public void A_stream_that_ends_because_Sindri_restarts_is_not_yet_a_lost_link()
    {
        var stream = HoldTheStream();
        Flow(async home =>
        {
            await _rig.Until(() => _rig.Sindri.Calls.Contains("GET /sindri/events"));
            (_rig.Machine.SindriRunning, _rig.Http.Up) = (false, false);
            stream.SetResult();
            await _rig.Until(() => _rig.Sindri.Calls.Where(static call => call == "GET /sindri/events").Take(3).Count() == 2, clock: true);
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, TestContext.Current.CancellationToken);
            Assert.Equal((true, null), (home.IsLive, home.Banner));
        });
    }

    [Fact]
    public void A_stream_that_ends_with_the_connection_leaves_the_phone_paired_and_reconnects_it()
    {
        var stream = HoldTheStream();
        Flow(async home =>
        {
            await _rig.Until(() => _rig.Sindri.Calls.Contains("GET /sindri/events"));
            _rig.Transport.Drop();
            stream.SetResult();
            await _rig.Until(() => !home.IsLive);
            Assert.Equal("Reconnecting to studio-mac…", home.Banner);
            await _rig.Until(() => home.IsLive, clock: true);
            Assert.Equal((home, 1), (_rig.App.Screen, _rig.Machine.PairsMinted));
        });
    }

    private TaskCompletionSource HoldTheStream()
    {
        _rig.Sindri.On("GET /sindri/events", string.Empty);
        return _rig.Sindri.Hold("GET /sindri/events");
    }

    [Fact]
    public void Coming_back_soon_probes_the_link_and_keeps_the_screen() => Flow(async home =>
    {
        await _rig.App.Leave();
        Assert.False(_rig.On<LockViewModel>().Asks);
        _rig.Transport.Drop();
        _rig.Clock.Advance(TimeSpan.FromMinutes(1));
        await _rig.App.Return();
        Assert.Same(home, _rig.App.Screen);
        await _rig.Until(() => home.IsLive, clock: true);
        Assert.Equal(1, _rig.Machine.PairsMinted);
    });

    [Fact]
    public void Another_computer_takes_over_only_once_it_is_connected() => Flow(async home =>
    {
        await _rig.Known(PhoneRig.Work);
        await home.OpenComputers.Run();
        _rig.Gate.PauseAt(FakeStep.Open);
        var second = _rig.Tap(row: 1);
        await _rig.Gate.Reached(FakeStep.Open);
        Assert.Equal(LinkPhase.Connected, _rig.LinkPhaseOf(0));
        _rig.Gate.Release(FakeStep.Open);
        await second;
        await _rig.Until(() => _rig.App.Screen is HomeViewModel home && home.Computer == PhoneRig.Work);
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Idle);
    });

    // A change is drawn from where the link stands when it arrives, which can be past what the change said. Here the old computer's change arrives when the
    // new one is already connected and has not yet said so.
    [Fact]
    public void A_connection_that_is_drawn_before_it_is_announced_still_shows_its_tabs() => Flow(async home =>
    {
        await _rig.Known(PhoneRig.Work);
        await home.OpenComputers.Run();
        _rig.Gate.PauseAt(FakeStep.Open);
        var second = _rig.Tap(row: 1);
        await _rig.Gate.Reached(FakeStep.Open);
        _rig.Gate.Release(FakeStep.Open);
        // why: the UI thread is held, so the link's own changes queue up behind this one
        Assert.True(SpinWait.SpinUntil(() => _rig.LinkPhaseOf(1) == LinkPhase.Connected, TimeSpan.FromSeconds(10)));
        _rig.App.Session.Listener!(PhoneRig.Studio.Id);
        await second;
        await _rig.Until(() => _rig.App.Screen is HomeViewModel home && home.Computer == PhoneRig.Work);
    });

    [Fact]
    public void The_connected_row_opens_the_tabs_again_without_a_new_connection() => Flow(async home =>
    {
        await home.OpenComputers.Run();
        var rows = _rig.On<ComputersViewModel>().Rows;
        Assert.Equal(("joi@studio-mac.local", "connected", PhoneTone.Ok), (rows[0].Address, rows[0].Status, rows[0].Tone));
        Assert.Equal("joi@work-mbp.local, never connected", rows[1].Spoken.Split(", ", 2)[1]);
        await _rig.Tap();
        Assert.Same(home, await _rig.Until<HomeViewModel>());
        Assert.Equal(1, _rig.Transport.SessionsOpened);
    });

    private void Flow(Func<HomeViewModel, Task> flow) => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        await flow(await _rig.Until<HomeViewModel>());
    });
}
