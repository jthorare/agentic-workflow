using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>A tab that reads nothing and shows nothing: the tabs beside the one a made-up screen is about.</summary>
internal sealed class PendingTab : ObservableObject, IPhoneTab
{
    public PhoneCommand Reload { get; } = new(static () => { });
}
