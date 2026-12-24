using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Linear;

/// <summary>
/// Whether an answer from Linear may move keyboard focus. A post or a save takes seconds, and the owner may be typing somewhere else by then: the next letters must not land on another
/// control. So focus moves only from inside the thing that asked, or from nowhere.
/// </summary>
internal static class LinearFocus
{
    /// <summary>Asks at the moment focus would move: only the view knows what holds it.</summary>
    /// <param name="view">The view, for its window.</param>
    /// <param name="asked">The parts of the view that asked: a thread's card, the comment box, the form. A part that isn't there is null.</param>
    /// <returns>True when nothing usable holds focus (the post itself disables or hides the box that had it), or something inside <paramref name="asked"/> does.</returns>
    internal static bool MayMove(Visual view, params Visual?[] asked)
    {
        var held = TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement();
        return held is not InputElement { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } at
            || ReferenceEquals(at, view) || at.IsVisualAncestorOf(view)
            || asked.Any(part => part is not null && (ReferenceEquals(part, at) || part.IsVisualAncestorOf(at)));
    }
}
