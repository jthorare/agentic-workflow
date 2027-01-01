using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

internal sealed class PendingTab : ObservableObject, IPhoneTab
{
    public PhoneCommand Reload { get; } = new(static () => { });
}
