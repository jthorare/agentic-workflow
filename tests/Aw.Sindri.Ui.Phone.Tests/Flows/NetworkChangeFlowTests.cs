using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The phone says it has another network: the app tells the link of the computer it is connected to.</summary>
[Trait("Lane", "unit")]
public sealed class NetworkChangeFlowTests
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Fact]
    public void Another_network_dials_again_when_the_old_tunnel_says_nothing() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        var old = _rig.Http.Hang(50001);

        _rig.System.ChangeNetwork();
        await _rig.Until(() => old.Asked.IsCompleted);
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);

        Assert.Equal(2, _rig.Transport.Opens);
        await _rig.Until(() => old.Cancelled);
    });

    [Fact]
    public void Another_network_while_the_app_is_away_dials_nothing() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        await _rig.App.Leave();
        var old = _rig.Http.Hang(50001);

        _rig.System.ChangeNetwork();
        _rig.Clock.Advance(TimeSpan.FromSeconds(20));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.False(old.Asked.IsCompleted);
        Assert.Equal(1, _rig.Transport.Opens);
    });

    [Fact]
    public void A_network_that_comes_after_an_unlock_brings_the_computer_back() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(6));
        await _rig.App.Return();
        _rig.Machine.Reachable = false;
        await _rig.On<LockViewModel>().Unlock.Run();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Reconnecting);

        _rig.Machine.Reachable = true;
        _rig.System.ChangeNetwork();

        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);
    });

    [Fact]
    public void A_first_connect_with_no_network_goes_on_when_the_network_comes() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        _rig.Machine.Reachable = false;
        await _rig.Tap();
        _ = await _rig.Until<FailureViewModel>();

        _rig.Machine.Reachable = true;
        _rig.System.ChangeNetwork();

        _ = await _rig.Until<HomeViewModel>(clock: true);
    });

    [Fact]
    public void A_first_connect_that_failed_is_not_dialled_off_the_screen_and_goes_on_at_the_return() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        var opens = _rig.Transport.Opens;
        _rig.Machine.Reachable = false;
        await _rig.Tap();
        _ = await _rig.Until<FailureViewModel>();
        await _rig.App.Leave();

        _rig.Machine.Reachable = true;
        _rig.System.ChangeNetwork();
        _rig.Clock.Advance(TimeSpan.FromSeconds(20));
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(opens + 1, _rig.Transport.Opens);
        await _rig.App.Return();

        _ = await _rig.Until<HomeViewModel>(clock: true);
    });

    [Fact]
    public void A_first_connect_that_failed_is_not_dialled_under_the_lock() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        _rig.Machine.Reachable = false;
        await _rig.Tap();
        _ = await _rig.Until<FailureViewModel>();
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(6));
        await _rig.App.Return();
        _ = _rig.On<LockViewModel>();
        var opens = _rig.Transport.Opens;
        _rig.Machine.Reachable = true;

        _rig.System.ChangeNetwork();
        _rig.Clock.Advance(TimeSpan.FromSeconds(20));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Equal(opens, _rig.Transport.Opens);
    });
}
