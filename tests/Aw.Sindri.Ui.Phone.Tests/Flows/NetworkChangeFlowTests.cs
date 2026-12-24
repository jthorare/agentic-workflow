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
        Assert.True(old.Cancelled);
    });

    [Fact]
    public void Another_network_under_the_lock_dials_nothing() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(5));
        await _rig.App.Return();
        _ = _rig.On<LockViewModel>();

        _rig.System.ChangeNetwork();
        _rig.Clock.Advance(TimeSpan.FromSeconds(20));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Equal(1, _rig.Transport.Opens);
    });
}
