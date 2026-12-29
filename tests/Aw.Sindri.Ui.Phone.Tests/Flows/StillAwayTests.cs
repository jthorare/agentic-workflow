using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The banner of a link that stays away: after 20 seconds it says why and offers a try (issue 6247).</summary>
[Trait("Lane", "unit")]
public sealed class StillAwayTests
{
    private const string Plain = "Reconnecting to studio-mac…";
    private const string Why = "Reconnecting to studio-mac: asleep or off";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Fact]
    public void A_link_away_for_20_seconds_says_why_and_offers_a_try() => Flow(async home =>
    {
        var from = await Lose(home);
        Assert.Equal((Plain, false), (home.Banner, home.OffersRetry));

        await _rig.Until(() => home.OffersRetry, clock: true);

        Assert.InRange((_rig.Clock.GetUtcNow() - from).TotalSeconds, 19, 30);
        Assert.StartsWith(Why, home.Banner, StringComparison.Ordinal);
        Assert.Equal(("Try again", PhoneTone.Warning), (home.RetryLabel, home.BannerTone));
    });

    [Fact]
    public void A_computer_that_stays_away_is_still_tried_after_many_tries() => Flow(async home =>
    {
        _ = await Lose(home);
        var opens = _rig.Transport.Opens;

        await _rig.Until(() => _rig.Transport.Opens >= opens + LinkRules.ReconnectTries + 2, clock: true);

        Assert.False(home.CanRetry);
        Assert.StartsWith(Why, home.Banner, StringComparison.Ordinal);
    });

    [Fact]
    public void The_banner_counts_down_to_the_next_try() => Frame(network: true, async (home, clock) =>
    {
        home.Follow(LinkState.Reconnecting(6, detail: null, LinkFailure.Unreachable) with { NextTry = clock.GetUtcNow() + TimeSpan.FromSeconds(30) });
        Assert.Equal(Plain, home.Banner);

        var redrawn = false;
        home.PropertyChanged += (_, e) => redrawn |= string.Equals(e.PropertyName, nameof(HomeViewModel.NextTry), StringComparison.Ordinal);
        (int Seconds, string Words)[] steps = [(20, "Next try in 10 s"), (1, "Next try in 9 s"), (9, "Trying now")];
        foreach (var (seconds, words) in steps)
        {
            redrawn = false;
            clock.Advance(TimeSpan.FromSeconds(seconds));
            await Task.Yield();
            await Task.Yield();
            Assert.Equal((true, Why, words), (redrawn, home.Banner, home.NextTry));
        }
    });

    // why: a link that keeps trying never ends on the card that has "Start Sindri", so the banner offers it
    [Fact]
    public void A_lost_link_to_a_stopped_Sindri_starts_it_from_the_banner_once_for_two_taps() => Flow(async home =>
    {
        _rig.Machine.SindriRunning = false;
        _rig.Transport.Drop();
        await _rig.Until(() => string.Equals(home.RetryLabel, "Start Sindri", StringComparison.Ordinal), clock: true);
        Assert.DoesNotContain(SindriCommands.Start, _rig.Transport.Commands, StringComparer.Ordinal);

        var tapped = home.Retry.Run();
        var again = home.Retry.Run();
        await _rig.Until(() => _rig.Transport.Commands.Contains(SindriCommands.Start, StringComparer.Ordinal), clock: true);
        _rig.Machine.SindriRunning = true;
        await _rig.Until(() => _rig.App.Screen is HomeViewModel { IsLive: true }, clock: true);
        await Soon(tapped);
        await Soon(again);

        _ = Assert.Single(_rig.Transport.Commands, static c => string.Equals(c, SindriCommands.Start, StringComparison.Ordinal));
    });

    [Fact]
    public void Try_again_dials_at_once() => Flow(async home =>
    {
        _ = await Lose(home);
        await _rig.Until(() => home.OffersRetry, clock: true);

        // why: the next countdown after a dial is the start of a long pause
        var before = _rig.Transport.Opens;
        await _rig.Until(() => _rig.Transport.Opens > before, clock: true);
        await _rig.Until(() => home.NextTry?.StartsWith("Next try in", StringComparison.Ordinal) == true, clock: true);

        // why: a dial waits out the gap after the last one, and the pause it is in by now is far longer
        _rig.Clock.Advance(LinkRules.DialGap);
        var (opens, at) = (_rig.Transport.Opens, _rig.Clock.GetUtcNow());

        await Soon(home.Retry.Run());

        Assert.Equal((opens + 1, at), (_rig.Transport.Opens, _rig.Clock.GetUtcNow()));
    });

    [Fact]
    public void A_tap_while_a_dial_hangs_shows_that_it_is_trying_and_starts_no_second_one() => Flow(async home =>
    {
        _rig.Gate.PauseAt(FakeStep.Open);
        var dialling = _rig.Gate.Reached(FakeStep.Open);
        _ = await Lose(home);
        await _rig.Until(() => dialling.IsCompleted && home.OffersRetry, clock: true);
        Assert.Equal(("Reconnecting to studio-mac: no answer yet", "Trying now", "Try again", false), (home.Banner, home.NextTry, home.RetryLabel, home.IsTrying));
        var opens = _rig.Transport.Opens;

        var tapped = home.Retry.Run();

        Assert.Equal(("Trying…", true, false), (home.RetryLabel, home.IsTrying, home.Retry.CanExecute(parameter: null)));
        await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.Equal((opens, false), (_rig.Transport.Opens, tapped.IsCompleted));
        _rig.Gate.Release(FakeStep.Open);
        await Soon(tapped);
        Assert.Equal(("Try again", false), (home.RetryLabel, home.IsTrying));
    });

    // why: a banner whose words or button came and went with every try would move the page under a finger
    [Fact]
    public void The_banner_stays_as_it_is_through_later_tries_and_ends_with_the_link() => Flow(async home =>
    {
        _ = await Lose(home);
        await _rig.Until(() => home.OffersRetry, clock: true);
        var shown = new HashSet<(string?, bool)>();
        home.PropertyChanged += (_, _) => shown.Add((home.Banner, home.OffersRetry));
        var opens = _rig.Transport.Opens;
        await _rig.Until(() => _rig.Transport.Opens >= opens + 3, clock: true);
        Assert.All(shown, static s =>
        {
            Assert.StartsWith(Why, s.Item1, StringComparison.Ordinal);
            Assert.True(s.Item2);
        });

        _rig.Machine.Reachable = true;
        await _rig.Until(() => home.IsLive, clock: true);
        Assert.Equal((null, false), (home.Banner, home.OffersRetry));

        _rig.Machine.Reachable = false;
        _rig.Transport.Drop();
        await _rig.Until(() => !home.IsLive);
        Assert.Equal((Plain, false), (home.Banner, home.OffersRetry));
    });

    [Fact]
    public void A_phone_that_cannot_use_its_key_says_so_at_once() => Flow(async home =>
    {
        _rig.Secrets.Refuses = true;
        _rig.Transport.Drop();

        await _rig.Until(() => home.Banner == "Reconnecting to studio-mac: this phone can't use its key", clock: true);
        Assert.False(home.OffersRetry);

        await _rig.Until(() => home.CanRetry, clock: true);
        Assert.Equal("Lost the connection: this phone can't use its key", home.Banner);
    });

    [Fact]
    public void A_reason_from_before_the_app_left_the_screen_does_not_come_back() => Frame(network: true, async (home, clock) =>
    {
        home.Follow(LinkState.Reconnecting(3, detail: null, LinkFailure.ConnectionRefused));
        home.Away(away: true);
        home.Away(away: false);
        home.Follow(LinkState.Reconnecting(1));
        clock.Advance(TimeSpan.FromSeconds(20));
        await Task.Yield();
        await Task.Yield();

        Assert.Equal("Reconnecting to studio-mac: no answer yet", home.Banner);
    });

    // why: the link drops the reason at a change of network; the banner must not hold on to it
    [Fact]
    public void A_reason_the_link_dropped_goes_from_the_banner_at_once() => Frame(network: true, async (home, clock) =>
    {
        home.Follow(LinkState.Reconnecting(3, detail: null, LinkFailure.ConnectionRefused));
        clock.Advance(TimeSpan.FromSeconds(20));
        await Task.Yield();
        await Task.Yield();
        Assert.Equal("Reconnecting to studio-mac: refused the connection", home.Banner);

        home.Follow(LinkState.Reconnecting(1));

        Assert.Equal("Reconnecting to studio-mac: no answer yet", home.Banner);
    });

    [Theory]
    [InlineData(true, LinkFailure.ConnectionRefused, "Reconnecting to studio-mac: refused the connection")]
    [InlineData(true, null, "Reconnecting to studio-mac: no answer yet")]
    public void The_reason_is_the_last_try_s(bool network, LinkFailure? lastTry, string words) => Frame(network, async (home, clock) =>
    {
        home.Follow(LinkState.Reconnecting(3, detail: null, lastTry));
        clock.Advance(TimeSpan.FromSeconds(19));
        await Task.Yield();
        Assert.Equal((Plain, false), (home.Banner, home.OffersRetry));

        clock.Advance(TimeSpan.FromSeconds(1));
        await Task.Yield();

        Assert.Equal((words, true), (home.Banner, home.OffersRetry));
    });

    // why: it is certain, and the person can act on it (issue 6310)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_network_is_said_at_once(bool checking) => Frame(network: false, async (home, clock) =>
    {
        home.Follow(checking ? LinkState.CheckingLink : LinkState.Reconnecting(1));
        Assert.Equal(("No network on this phone", false), (home.Banner, home.OffersRetry));

        clock.Advance(TimeSpan.FromSeconds(20));
        await Task.Yield();
        await Task.Yield();

        Assert.Equal(("No network on this phone", true), (home.Banner, home.OffersRetry));
    });

    [Fact]
    public void Time_off_the_screen_does_not_count() => Frame(network: true, async (home, clock) =>
    {
        home.Follow(LinkState.Reconnecting(1));
        clock.Advance(TimeSpan.FromSeconds(15));
        home.Away(away: true);
        clock.Advance(TimeSpan.FromMinutes(5));
        home.Away(away: false);
        clock.Advance(TimeSpan.FromSeconds(19));
        await Task.Yield();

        Assert.Equal((Plain, false), (home.Banner, home.OffersRetry));
    });

    // why: what a try met can be the ssh library's own sentence, which may name an address
    [Fact]
    public void A_link_that_gave_up_says_it_in_the_phone_s_words()
    {
        _rig.KeepTrying = false;   // why: the app's own link gives up only when the phone can't use its key
        Flow(async home =>
        {
            _ = await Lose(home);

            await _rig.Until(() => home.CanRetry, clock: true);

            Assert.Equal(("Lost the connection: asleep or off", "Retry", true), (home.Banner, home.RetryLabel, home.OffersRetry));
        });
    }

    // why: at the unlock the computer's ssh server may not be up yet (issue 6310)
    [Fact]
    public void A_computer_that_is_back_after_the_unlock_takes_the_banner_away_without_a_tap() => Flow(async home =>
    {
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(6));
        await _rig.App.Return();
        _rig.Machine.Reachable = false;
        await _rig.On<LockViewModel>().Unlock.Run();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Reconnecting, clock: true);
        var back = _rig.On<HomeViewModel>();
        // The screen hears of the link's state after the link has it.
        await _rig.Until(() => back.Banner == Plain);
        Assert.False(back.CanRetry);

        _rig.Machine.Reachable = true;

        await _rig.Until(() => back.IsLive, clock: true);
        Assert.Null(back.Banner);
    });

    private static Task Soon(Task work) => work.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    private static void Frame(bool network, Func<HomeViewModel, FakeTimeProvider, Task> body) => UiPump.Run(async () =>
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var home = new HomeViewModel(PhoneRig.Studio, static () => Task.CompletedTask, static () => { }, banner: new AwayBanner(() => network, clock));
        await body(home, clock);
        home.Drop();
    });

    // The link is up, then its session drops and nothing answers. Gives the time of the drop.
    private async Task<DateTimeOffset> Lose(HomeViewModel home)
    {
        _rig.Machine.Reachable = false;
        var from = _rig.Clock.GetUtcNow();
        _rig.Transport.Drop();
        await _rig.Until(() => !home.IsLive);
        return from;
    }

    private void Flow(Func<HomeViewModel, Task> then) => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        await _rig.Tap();
        await then(await _rig.Until<HomeViewModel>());
    });
}
