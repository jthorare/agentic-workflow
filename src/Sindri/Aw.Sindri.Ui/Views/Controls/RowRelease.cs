using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Controls;

/// <summary>Shared whole-row click guard (#2592): left-button release inside a row, outside child buttons and any excluded action container.</summary>
internal static class RowRelease
{
    /// <summary>True when <paramref name="e"/> is a left-button release inside <paramref name="row"/>, outside child buttons and <paramref name="exclude"/>.</summary>
    /// <param name="row">The clickable row surface.</param>
    /// <param name="e">The pointer release event.</param>
    /// <param name="exclude">Optional child action container whose visible bounds belong to its own controls even when a button is disabled or showing confirm text.</param>
    /// <returns>True when the release should open the row.</returns>
    internal static bool Opens(Control row, PointerReleasedEventArgs e, Control? exclude = null) =>
        e.InitialPressMouseButton == MouseButton.Left
        && new Rect(row.Bounds.Size).Contains(e.GetPosition(row))
        && (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is null
        && (exclude is not { IsEffectivelyVisible: true } || !new Rect(exclude.Bounds.Size).Contains(e.GetPosition(exclude)));
}
