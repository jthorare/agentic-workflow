namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What VoiceOver says of anything that opens and closes a list. Avalonia gives iOS no expanded state, so it is part of the name.</summary>
internal static class OpenState
{
    internal static string Spoken(string says, bool isOpen) => says + (isOpen ? ", expanded" : ", collapsed");
}
