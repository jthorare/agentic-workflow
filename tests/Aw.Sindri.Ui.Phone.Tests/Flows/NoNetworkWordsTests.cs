using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>With no network on the phone, the screens say so and don't blame the computer. The phone's word chooses text only: every dial is made as before.</summary>
[Trait("Lane", "unit")]
public sealed class NoNetworkWordsTests
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Fact]
    public void A_first_connect_says_that_this_phone_has_no_network_and_keeps_Retry() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        var opens = _rig.Transport.Opens;
        (_rig.Machine.Reachable, _rig.System.HasNetwork) = (false, false);

        await _rig.Tap();
        var card = (await _rig.Until<FailureViewModel>()).Card;

        Assert.Equal("This phone has no network", card.Title);
        Assert.Equal(["Connect to Wi-Fi or mobile data. Sindri connects when the network is back."], card.Lines);
        _ = Assert.Single(card.Buttons);
        Assert.Equal(opens + 1, _rig.Transport.Opens);
    });

    [Fact]
    public void A_computer_that_was_never_paired_is_not_promised_a_connect() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        (_rig.Machine.Reachable, _rig.System.HasNetwork) = (false, false);

        await _rig.Tap();
        var card = (await _rig.Until<FailureViewModel>()).Card;

        Assert.Equal(["Connect to Wi-Fi or mobile data."], card.Lines);
    });

    [Fact]
    public void A_second_computer_is_not_promised_a_connect_while_the_first_is_up() => new TwoComputers().Run();

    [Fact]
    public void Home_after_an_unlock_says_it_in_the_banner_and_offers_a_try() => _rig.Run(async () =>
    {
        var home = await LockedAndUnlocked(reachable: false, hasNetwork: false);

        // why: the clock stands still, so the words wait for nothing
        await _rig.Until(() => string.Equals(home().Banner, "No network on this phone", StringComparison.Ordinal));

        Assert.False(home().CanRetry);
        // why: the closed link from before the unlock can still be drawn for a moment, and it offers a try too. This is the late offer, while the phone tries
        await _rig.Until(() => home() is { OffersRetry: true, CanRetry: false }, clock: true);
        Assert.Equal("No network on this phone", home().Banner);
    });

    [Fact]
    public void With_a_network_the_banner_is_still_about_the_computer() => _rig.Run(async () =>
    {
        var home = await LockedAndUnlocked(reachable: false, hasNetwork: true);

        // why: the reason is said after 20 seconds of trying
        await _rig.Until(() => home().Banner?.Contains("asleep or off", StringComparison.Ordinal) == true, clock: true);
    });

    [Fact]
    public void A_dial_that_works_shows_connected_whatever_the_phone_said() => _rig.Run(async () =>
    {
        var home = await LockedAndUnlocked(reachable: true, hasNetwork: false);

        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);
        await _rig.Until(() => home().Banner is null);
    });

    private sealed class TwoComputers
    {
        private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));

        internal void Run() => _rig.Run(async () =>
        {
            await _rig.Paired(PhoneRig.Work);
            await _rig.Known(PhoneRig.Studio);
            await _rig.Tap();
            await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
            (_rig.Machine.Reachable, _rig.System.HasNetwork) = (false, false);

            await _rig.Tap(1);
            var card = (await _rig.Until<FailureViewModel>()).Card;

            Assert.Equal(["Connect to Wi-Fi or mobile data."], card.Lines);
        });
    }

    private async Task<Func<HomeViewModel>> LockedAndUnlocked(bool reachable, bool hasNetwork)
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(6));
        await _rig.App.Return();
        (_rig.Machine.Reachable, _rig.System.HasNetwork) = (reachable, hasNetwork);
        await _rig.On<LockViewModel>().Unlock.Run();
        return _rig.On<HomeViewModel>;
    }
}
