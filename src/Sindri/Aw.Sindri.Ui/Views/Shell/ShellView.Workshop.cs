using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Views.Workshop;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The Workshop's web page and the shell's keys (<see cref="ShellView"/>, continued; issue 7046): what is typed into the page stays there, and the page can't keep the keyboard.</summary>
internal sealed partial class ShellView
{
    // A key in a text field or in a web page is typed there and is none of the shell's single keys.
    private static bool IsTyping(KeyEventArgs e) => e.Source is TextBox || InWebPage(e);

    private static bool InWebPage(KeyEventArgs e) => (e.Source as Visual)?.FindAncestorOfType<WebSurface>() is not null;

    // On the way down to a web page, which spends every key it gets: the palette, Settings and the step to another region are taken first.
    private void TakeFromWebPage(object? sender, KeyEventArgs e)
    {
        var isShells = (e.KeyModifiers == _command && e.Key is Key.K or Key.OemComma) || RegionStep(e.Key, e.KeyModifiers, OperatingSystem.IsMacOS()) is not null;
        if (isShells && InWebPage(e))
        {
            TakeKey(e);
        }
    }
}
