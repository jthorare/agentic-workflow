using Avalonia.Controls;
using Avalonia.Input;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views;

/// <summary>The macOS Mate menu (<see cref="SindriApp"/>, continued): Cmd+Shift+M as a menu key equivalent, so AppKit hands the chord to Sindri whichever control has focus (Boards PR 8).</summary>
public sealed partial class SindriApp
{
    /// <summary>The Mate menu's headers: the menu, then its one item.</summary>
    internal static readonly string[] MateMenuHeaders = ["Mate", "Centralized Mate"];

    /// <summary>Adds the Mate menu to the app's native menu. macOS only: elsewhere the window handles Ctrl+Shift+M itself.</summary>
    /// <param name="shell">The shell whose Mate drawer the item opens and closes.</param>
    internal void AddMateMenu(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        var menu = NativeMenu.GetMenu(this);
        if (menu is null)
        {
            menu = [];
            NativeMenu.SetMenu(this, menu);
        }

        var toggle = new NativeMenuItem { Header = MateMenuHeaders[1], Gesture = new KeyGesture(Key.M, KeyModifiers.Meta | KeyModifiers.Shift) };
        toggle.Click += (_, _) => shell.PressMate();
        menu.Items.Add(new NativeMenuItem { Header = MateMenuHeaders[0], Menu = [toggle] });
    }
}
