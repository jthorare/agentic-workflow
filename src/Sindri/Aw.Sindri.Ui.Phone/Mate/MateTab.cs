using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>The Mate tab: the chat, and the Mate's terminal one tap away.</summary>
internal sealed class MateTab(PhoneMateViewModel mate, MateChat chat) : ObservableObject, IPhoneTab, IDisposable
{
    public PhoneMateViewModel Mate { get; } = mate;

    public MateChat Chat { get; } = chat;

    public PhoneCommand Reload => Mate.Reload;

    public PhoneCommand OpenTerminal { get; } = new(static () => { });

    public PhoneCommand Back { get; } = new(static () => { });

    public bool IsWide { get; set; }

    public bool ShowsTerminal => false;

    public bool ShowsChat => false;

    public void Dispose() => Mate.Dispose();
}
