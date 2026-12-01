using Avalonia;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Views.Context.Whole;

/// <summary>The concept Map tab's canvas (<see cref="WholeMapCanvas"/>, continued; #4830): the same drawing pass over the opened concept's cut map.</summary>
internal sealed partial class WholeMapCanvas
{
    /// <summary>Gets or sets a value indicating whether this canvas draws the opened concept's cut map instead of the stage's own answer.</summary>
    internal bool UseConceptMap { get; set; }

    // What this canvas draws: the cut map on the Map tab's canvas, else what the stage shows. The two never mix, so no key of one is read against the other.
    private WholeMapGeometry? ShownGeometry => UseConceptMap ? Map?.ConceptMapGeometry : Map?.Shown;

    // The top-most node under a point of the cut map (it has no tiles).
    private string? ConceptKeyAt(Point at) => ShownGeometry?.Nodes.LastOrDefault(n => n.Rect.Contains(at.X, at.Y))?.Key;

    // A click on the cut map opens the node's panel; empty canvas closes it. Nothing is pinned and no drill starts (#4830).
    private void ClickConceptMap(Point at)
    {
        if (Map is not { } map)
        {
            return;
        }

        if (ConceptKeyAt(at) is { } key)
        {
            _ = map.Panel.Open(key);
        }
        else
        {
            _ = map.Panel.Close();
        }
    }
}
