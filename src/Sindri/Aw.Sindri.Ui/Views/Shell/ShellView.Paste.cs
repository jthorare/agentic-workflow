using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The shell window (continued; issue 6088): a paste that no field, terminal, web page or layer takes may be a card's link.</summary>
internal sealed partial class ShellView
{
    // never marked handled: the paste is only looked at
    private bool PasteKey(KeyEventArgs e)
    {
        if (e is { Key: Key.V, KeyModifiers: KeyModifiers.Control or KeyModifiers.Meta }
            && Shell is { IsChromeVisible: true, IsNavigationEnabled: true } shell && !AnyLayerOpen(shell)
            && !IsTyping(e) && (e.Source as Visual)?.FindAncestorOfType<TerminalView>(includeSelf: true) is null)
        {
            _ = OpenPasted(shell);
        }

        return false;
    }

    private async Task OpenPasted(ViewModels.Shell.ShellViewModel shell)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            shell.Palette.PasteLink(await clipboard.TryGetTextAsync().ConfigureAwait(true));
        }
    }
}
