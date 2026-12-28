using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>What a tab of a connected computer announces reaches VoiceOver.</summary>
[Trait("Lane", "integration")]
public sealed class AnnounceWiringFlowTests
{
    [Fact]
    public void A_tab_speaks_through_the_phone()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        PhoneTabContext? kept = null;
        rig.Tabs = [new PhoneTabKind("Probe", context => { kept = context; return new Page(); }, static () => new object())];

        rig.Run(async () =>
        {
            await rig.Known(PhoneRig.Studio);
            await rig.Tap();
            _ = await rig.Until<HomeViewModel>();
            kept!.Announce("30 older messages loaded");
        });

        Assert.Equal([("30 older messages loaded", false)], rig.System.Announced);
    }

    private sealed class Page : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);
    }
}
