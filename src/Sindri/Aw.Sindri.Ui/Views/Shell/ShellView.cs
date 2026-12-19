using Avalonia.Controls;

namespace Aw.Sindri.Ui.Views.Shell;

#pragma warning disable MA0182 // why: a stub until the shell window's content moves here; the app and the window place it then

/// <summary>
/// The shell as a view (UI spec §3.2): what the shell window shows, with no window of its own, so a head with one
/// view (a phone) shows the same shell. A stub for now: the shell's content is still in the shell window.
/// </summary>
internal sealed class ShellView : UserControl
{
    /// <summary>Where the app puts Settings' view at start-up.</summary>
    internal ContentControl SettingsSlot { get; } = new();
}
