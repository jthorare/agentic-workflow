using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class ChatFolderFlowTests
{
    [Fact]
    public void A_connected_computer_s_tabs_get_the_folder_where_chats_are_kept()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        rig.Store.ChatFolder = "chats";
        string? given = null;
        rig.Tabs = [new PhoneTabKind("Probe", context => { given = context.ChatFolder; return new Probe(); }, static () => new object())];

        rig.Run(async () =>
        {
            await rig.Paired(PhoneRig.Studio);
            await rig.Tap();
            _ = await rig.Until<HomeViewModel>();
        });

        Assert.Equal("chats", given);
    }

    private sealed class Probe : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);
    }
}
