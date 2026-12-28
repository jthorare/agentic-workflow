using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Agents;
using Aw.Sindri.Ui.Views.Terminal;
using Aw.Sindri.Ui.Views.Work;
using Aw.Sindri.Ui.Views.Workshop;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The shell window (continued; issue 6088): a paste that no field, terminal, web page or layer takes may be a card's link.</summary>
internal sealed partial class ShellView
{
    // never marked handled: the paste is only looked at
    private bool PasteKey(KeyEventArgs e)
    {
        if (e.Key == Key.V && e.KeyModifiers == _command && Shell is { } shell && TakesPaste(shell, e.Source as Visual))
        {
            _ = OpenPasted(shell, ReadClipboard);
        }

        return false;
    }

    // Not while a layer, a menu or a question is up, and not where the paste belongs to what has the keys.
    private bool TakesPaste(ShellViewModel shell, Visual? target) =>
        shell is { IsChromeVisible: true, IsNavigationEnabled: true } && !AnyLayerOpen(shell) && !Asking()
        && target?.GetSelfAndVisualAncestors().Any(TakesKeys) != true;

    private static bool TakesKeys(Visual visual) =>
        visual is TextBox or WebSurface or TerminalView or EmbeddedTerminalPane or WallPaneCard or MenuBase or MenuItem or FlyoutPresenter;

    // a view that asks before it does something carries the class "asks"
    private bool Asking() =>
        this.GetVisualDescendants().OfType<Control>().Any(static view => view.Classes.Contains("asks") && view.IsEffectivelyVisible);

    private Task<string?> ReadClipboard() => TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? clipboard.TryGetTextAsync() : Task.FromResult<string?>(null);

    // why: the read takes a while, so what may take the paste is asked again after it
    internal async Task OpenPasted(ShellViewModel shell, Func<Task<string?>> read)
    {
        string? text;
        try
        {
            text = await read().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is TimeoutException or ExternalException or IOException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            return;   // nothing was asked for by name, so there is nothing to say
        }

        if (TakesPaste(shell, TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual))
        {
            shell.Palette.PasteLink(text);
        }
    }
}
