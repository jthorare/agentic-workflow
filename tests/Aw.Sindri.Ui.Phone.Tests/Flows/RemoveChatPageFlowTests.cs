using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A page that is still up could write its chat's file again after the computer's files went.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoveChatPageFlowTests
{
    [Fact]
    public void A_removed_computer_s_page_is_dropped_before_its_chats_are()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        var page = new Page();
        Action<PhonePage>? show = null;
        rig.Tabs = [new PhoneTabKind("Probe", context => { show = context.Show; return new Page(); }, static () => new object())];
        bool? droppedFirst = null;
        rig.Store.Forgetting = () => droppedFirst = page.Dropped;

        rig.Run(async () =>
        {
            await rig.Known(PhoneRig.Studio);
            await rig.Tap();
            var home = await rig.Until<HomeViewModel>();
            show!(new PhonePage("s1", page, static () => new object()));
            await home.OpenComputers.Run();
            await rig.On<ComputersViewModel>().ToggleEdit.Run();
            await rig.Tap();
            await rig.On<ComputerFormViewModel>().Remove.Run();
            await rig.On<RemoveComputerViewModel>().Remove.Run();
        });

        Assert.True(droppedFirst);
    }

    private sealed class Page : ObservableObject, IPhoneTab, IDisposable
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);

        internal bool Dropped { get; private set; }

        public void Dispose() => Dropped = true;
    }
}
