using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class LockFlowTests
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Fact]
    public void A_new_phone_opens_locked_and_shows_nothing_else_until_the_owner_passes() => UiPump.Run(async () =>
    {
        _rig.Lock.Passes = false;
        var locked = _rig.On<LockViewModel>();
        Assert.Equal((true, "Unlock with Face ID"), (locked.Asks, locked.Label));
        await locked.Unlock.Run();
        _ = _rig.On<LockViewModel>();
        Assert.Equal(0, _rig.Transport.Opens);
        _rig.Lock.Passes = true;
        await locked.UsePasscode.Run();
        _ = _rig.On<ComputersViewModel>();
        Assert.Equal([UnlockMethod.Biometrics, UnlockMethod.Passcode], _rig.Lock.Asked);
    });

    [Fact]
    public void The_passcode_is_offered_once_when_the_phone_has_no_other_check_and_beside_it_when_it_has() => _rig.Run(async () =>
    {
        _rig.Lock.Name = IAppLock.Passcode;
        var locked = await LockAgain();
        Assert.Equal(("Unlock with passcode", false), (locked.Label, locked.OffersPasscode));

        await locked.Unlock.Run();
        _rig.Lock.Name = "Touch ID";
        locked = await LockAgain();
        Assert.Equal(("Unlock with Touch ID", true), (locked.Label, locked.OffersPasscode));
    });

    [Fact]
    public void A_phone_without_a_passcode_is_not_locked_out() => UiPump.Run(() =>
    {
        _rig.Lock.IsAvailable = false;
        _ = _rig.On<ComputersViewModel>();
        return Task.CompletedTask;
    });

    [Fact]
    public void After_five_minutes_away_it_locks_closes_the_link_and_unlocking_brings_it_back() => _rig.Run(async () =>
    {
        var home = await Home();
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(5));
        await _rig.App.Return();
        var locked = _rig.On<LockViewModel>();
        Assert.True(locked.Asks);
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
        var opens = _rig.Transport.Opens;

        await locked.Unlock.Run();
        Assert.Same(home, _rig.App.Screen);
        await _rig.Until(() => home.IsLive);
        Assert.Equal(opens + 1, _rig.Transport.Opens);
        Assert.Equal((0, 1), (_rig.Transport.PasswordUses, _rig.Machine.PairsMinted));
    });

    [Fact]
    public void A_yes_that_comes_after_the_app_left_again_does_not_unlock() => _rig.Run(async () =>
    {
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(5));
        await _rig.App.Return();
        _rig.Lock.Waits = new TaskCompletionSource<bool>();
        var asked = _rig.On<LockViewModel>().Unlock.Run();
        await _rig.App.Leave();
        _rig.Lock.Waits.SetResult(true);
        await asked;
        await _rig.App.Return();
        Assert.True(_rig.On<LockViewModel>().Asks);
    });

    // why: the same words a second time are the answer to the second press
    [Fact]
    public void Each_refused_press_is_spoken_and_clears_the_old_words_first() => _rig.Run(async () =>
    {
        await _rig.On<ComputersViewModel>().OpenLock.Run();
        var settings = _rig.On<LockSettingsViewModel>();
        _rig.Lock.Passes = false;
        await settings.Toggle.Run();
        _rig.System.Announced.Clear();
        _rig.Lock.Waits = new TaskCompletionSource<bool>();

        var second = settings.Toggle.Run();
        Assert.Null(settings.Problem);
        _rig.Lock.Waits.SetResult(false);
        await second;

        Assert.Equal([(PhoneLabels.LockUnchanged, true)], _rig.System.Announced);
    });

    [Fact]
    public void Turning_the_lock_off_or_making_it_wait_longer_asks_the_owner_and_sooner_does_not() => _rig.Run(async () =>
    {
        _rig.Lock.Asked.Clear();
        await _rig.On<ComputersViewModel>().OpenLock.Run();
        var settings = _rig.On<LockSettingsViewModel>();
        Assert.Equal((true, TimeSpan.FromMinutes(5)), (settings.IsOn, settings.After));

        await settings.Choices.Single(static c => c.Label == "After 1 minute").Choose.Run();
        Assert.Empty(_rig.Lock.Asked);
        Assert.Equal(TimeSpan.FromMinutes(1), _rig.Store.Data.LockAfter);

        _rig.Lock.Passes = false;
        await settings.Toggle.Run();
        await settings.Choices.Single(static c => c.Label == "After 15 minutes").Choose.Run();
        Assert.Equal(2, _rig.Lock.Asked.Count);
        Assert.Equal((true, TimeSpan.FromMinutes(1)), (_rig.Store.Data.LockOn, _rig.Store.Data.LockAfter));
        Assert.NotNull(settings.Problem);

        _rig.Lock.Passes = true;
        await settings.Toggle.Run();
        Assert.False(_rig.Store.Data.LockOn);
        await settings.Back.Run();
        Assert.Equal("Off", _rig.On<ComputersViewModel>().LockLine);
    });

    [Fact]
    public void A_phone_that_cannot_check_its_owner_cannot_turn_the_lock_on() => _rig.Run(async () =>
    {
        _rig.Lock.IsAvailable = false;
        await _rig.On<ComputersViewModel>().OpenLock.Run();
        var settings = _rig.On<LockSettingsViewModel>();
        Assert.False(settings.IsOn);
        await settings.Toggle.Run();
        Assert.Contains("no passcode", settings.Problem, StringComparison.Ordinal);
    });

    private async Task<HomeViewModel> Home()
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        return await _rig.Until<HomeViewModel>();
    }

    private async Task<LockViewModel> LockAgain()
    {
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(5));
        await _rig.App.Return();
        return _rig.On<LockViewModel>();
    }
}
