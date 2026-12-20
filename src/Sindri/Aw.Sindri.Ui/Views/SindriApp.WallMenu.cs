using Avalonia.Controls;
using Avalonia.Input;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views;

/// <summary>The macOS Wall menu (<see cref="SindriApp"/>, continued): Cmd+` and Cmd+Shift+` as menu key equivalents, so AppKit hands them to Sindri instead of cycling windows.</summary>
public sealed partial class SindriApp
{
    /// <summary>Menu item headers of the Wall menu, in order: the top item, next pane, previous pane.</summary>
    internal static readonly string[] WallMenuHeaders = ["Wall", "Next pane", "Previous pane"];

    /// <summary>Adds the Wall menu to the app's native menu. macOS only: elsewhere the window handles the chords itself (Ctrl+` / Ctrl+Shift+`).</summary>
    /// <param name="shell">The shell whose Wall the items step.</param>
    internal void AddWallMenu(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        var menu = NativeMenu.GetMenu(this);
        if (menu is null)
        {
            menu = [];
            NativeMenu.SetMenu(this, menu);
        }

        var next = new NativeMenuItem { Header = WallMenuHeaders[1], Gesture = new KeyGesture(Key.OemTilde, KeyModifiers.Meta) };
        var previous = new NativeMenuItem { Header = WallMenuHeaders[2], Gesture = new KeyGesture(Key.OemTilde, KeyModifiers.Meta | KeyModifiers.Shift) };
        next.Click += (_, _) => StepWall(shell, "Cmd+OemTilde");
        previous.Click += (_, _) => StepWall(shell, "Cmd+Shift+OemTilde");
        menu.Items.Add(new NativeMenuItem { Header = WallMenuHeaders[0], Menu = [next, previous] });
    }

    // Does nothing off Work -> Wall: the menu item is always there, the chord only means something on the Wall.
    internal static bool StepWall(ShellViewModel shell, string chord) => shell.IsWallShown && shell.Wall.HandleChord(chord);
}
