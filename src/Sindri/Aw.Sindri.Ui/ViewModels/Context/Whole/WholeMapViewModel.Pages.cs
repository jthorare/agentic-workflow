using Aw.Sindri.Contracts.Context;

namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>
/// A concept's pages and actions (<see cref="WholeMapViewModel"/>, continued, pages spec §3.4): the Pages tab of an opened concept's list shows them (#4274), and so does the Why drill
/// of a concept's own map, beside its decisions and records.
/// </summary>
internal sealed partial class WholeMapViewModel
{
    private string? _conceptKey;

    /// <summary>Gets the Pages and actions section.</summary>
    public PagesSectionViewModel Pages { get; } = new();

    /// <summary>Raised when the section's Try again is pressed: the page reads the concept's map again.</summary>
    internal event EventHandler? PagesRetryRequested;

    /// <summary>Try again on the section.</summary>
    internal void RetryPages() => PagesRetryRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Raised when the section is on screen with an answer's pages: the page counts the suggested ones it lists as seen (pages spec §3.5). Never raised by a read alone.</summary>
    internal event EventHandler? PagesShown;

    /// <summary>Gets a value indicating whether the section shows: the Pages tab of a concept's list is chosen, or a concept's Why band is drilled into.</summary>
    public bool ShowPages => HasConcept && (_drilled == WholeBand.Intent || IsPagesTab);

    /// <summary>The concept's own map was read for the Pages tab: the section lists its pages. An answer that lands after the tab was left is dropped.</summary>
    /// <param name="answer">The concept's map, with its pages, their actions and the edges between them.</param>
    internal void ShowConceptPages(WholeMapView answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (IsPagesTab)
        {
            Pages.Show(answer, _conceptKey);
            NotePagesShown();
        }
    }

    /// <summary>The read for the Pages tab failed: the section's failure line with Try again.</summary>
    internal void ConceptPagesFailed() => PagesFollow(answer: null, failed: true);

    // The one place that says the section showed pages: it is on screen and holds an answer, not a loading or failure line.
    private void NotePagesShown()
    {
        if (ShowPages && !Pages.IsLoading && !Pages.IsFailed)
        {
            PagesShown?.Invoke(this, EventArgs.Empty);
        }
    }

    // The section follows the whole map's reads of a concept: loading, failed, or the answer's pages.
    private void PagesFollow(WholeMapView? answer, bool failed = false)
    {
        if (!HasConcept)
        {
            Pages.Clear();
        }
        else if (answer is not null)
        {
            Pages.Show(answer, _conceptKey);
        }
        else if (failed)
        {
            Pages.Failed();
        }
        else
        {
            Pages.Loading();
        }
    }
}
