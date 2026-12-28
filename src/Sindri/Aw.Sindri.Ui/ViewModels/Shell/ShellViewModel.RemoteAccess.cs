using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Remote;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>Settings' Remote access card in the shell (<see cref="ShellViewModel"/>, continued): read when Settings opens and, while it is shown, again on connect and after every event.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Remote access card.</summary>
    public RemoteAccessViewModel RemoteAccess => field ??= InitRemoteAccess();

    private RemoteAccessViewModel InitRemoteAccess()
    {
        var card = new RemoteAccessViewModel(Health.ApiUrl, _api, _clock, Health.Catalog.Clipboard, OperatingSystem.IsMacOS());
        Health.Follow((_, token) => CurrentPage == PageId.Settings ? card.Refresh(token) : Task.CompletedTask);
        return card;
    }
}
