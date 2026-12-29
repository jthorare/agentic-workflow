using System.ComponentModel;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>The page around a chat: what of the chat's look it decides.</summary>
internal interface IChatHost : INotifyPropertyChanged
{
    /// <summary>Gets a value indicating whether what waits above the box may lead the page.</summary>
    public bool ChatMayScroll { get; }

    /// <summary>Gets what waits above the box, or null.</summary>
    public string? ChatLeads { get; }

    /// <summary>Gets a value indicating whether the message box shows.</summary>
    public bool ShowsBox { get; }

    /// <summary>Gets a value indicating whether anything stands under the messages: the box, the line, or both.</summary>
    public bool ShowsFoot => ShowsBox;

    /// <summary>Gets the one line above the box, or null.</summary>
    public string? BoxLine => null;

    /// <summary>Gets a value indicating whether <see cref="BoxLine"/> warns of a lost link or a message, and so is not to give way to another line.</summary>
    public bool BoxLineWarns => false;

    /// <summary>Gets a value indicating whether the chat may offer to open the terminal.</summary>
    public bool OffersTerminal { get; }

    /// <summary>Gets a value indicating whether that button is the one to tap while the other side asks.</summary>
    public bool AskingIsMain { get; }

    /// <summary>Gets what opens the terminal.</summary>
    public PhoneCommand OpenTerminal { get; }
}
