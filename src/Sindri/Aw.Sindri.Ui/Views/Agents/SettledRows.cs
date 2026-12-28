using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Views.Agents;

/// <summary>
/// Since when each warning row has been where it is (issue 6113). The warning changes under a still pointer, so a press on a row that only just came there
/// was meant for what was there before.
/// </summary>
/// <param name="root">The view the places are measured in.</param>
internal sealed class SettledRows(Control root)
{
    private static readonly TimeSpan _settle = TimeSpan.FromMilliseconds(500);

    private Dictionary<SimilarSessionRow, (Point? At, long Since)> _places = [];

    /// <summary>The clock the age of a place is told by.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>Notes where the rows are now; called after each layout pass.</summary>
    /// <param name="warning">What holds the rows.</param>
    internal void Note(Control warning)
    {
        var next = new Dictionary<SimilarSessionRow, (Point? At, long Since)>();
        foreach (var button in warning.GetVisualDescendants().OfType<Button>())
        {
            if (warning.IsVisible && button.DataContext is SimilarSessionRow row)
            {
                var at = button.TranslatePoint(default, root);
                next[row] = _places.TryGetValue(row, out var place) && place.At == at ? place : (at, Clock.GetTimestamp());
            }
        }

        _places = next;
    }

    /// <summary>True when the row has been in its place long enough to be the one the person means.</summary>
    /// <param name="row">The pressed row.</param>
    /// <returns>False for a row that only just appeared or moved.</returns>
    internal bool IsSettled(SimilarSessionRow row) => _places.TryGetValue(row, out var place) && Clock.GetElapsedTime(place.Since) >= _settle;
}
