using Aw.Sindri.Contracts.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>
/// An opened concept's Pages and actions section (<see cref="ContextPageViewModel"/>, continued; #4274, pages spec §3.4, §3.5): the Pages tab of the concept's member list reads the
/// concept's own map (no tab) for the section alone, the list stays on the stage; the suggested pages count as seen once the section showed them.
/// </summary>
internal sealed partial class ContextPageViewModel
{
    private int _pagesRead;   // the newest read for the Pages tab: an older answer that lands later is dropped

    /// <summary>Gets the newest read for the Pages tab, with the seen write that follows it; complete when none runs.</summary>
    internal Task ConceptPagesRead { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the newest write of the seen store after the section showed its pages; complete when none runs.</summary>
    internal Task SeenWritten { get; private set; } = Task.CompletedTask;

    // Registered once with the whole map's other events.
    private void InitConceptPages()
    {
        Whole.ConceptPagesRequested += (_, _) => ConceptPagesRead = ReadConceptPages(CancellationToken.None);
        Whole.PagesRetryRequested += (_, _) => RetryPages();
        Whole.PagesShown += (_, _) => SeenWritten = OpenedConceptId is { } opened ? MarkSuggestedSeen(opened) : Task.CompletedTask;
    }

    // Try again on the section: under the Pages tab only its own read runs again; on a Why drill the concept's map does.
    private void RetryPages()
    {
        if (Whole.IsPagesTab)
        {
            ConceptPagesRead = ReadConceptPages(CancellationToken.None);
        }
        else
        {
            _ = ReadWhole(CancellationToken.None);
        }
    }

    // The concept's own map, asked without a tab: the answer that holds the pages, their actions and the edges the section's rows are made of (a list answer names the page keys only).
    private async Task ReadConceptPages(CancellationToken cancellationToken)
    {
        if (Ports.ApiUrl() is not { } api || OpenedConceptId is not { } concept)
        {
            return;
        }

        var asked = ++_pagesRead;
        Whole.Pages.Loading();
        try
        {
            var read = await Ports.Api.WholeMap(api, new WholeMapQuery("auto", Area: null, [], MapVersion: null, Draft: false, Repo: _repo, Concept: concept), cancellationToken).ConfigureAwait(true);
            if (read.IsSuccess && IsNewestPagesRead(asked, concept))
            {
                Whole.ShowConceptPages(read.Value);
                await SeenWritten.ConfigureAwait(true);
            }
        }
        finally
        {
            if (IsNewestPagesRead(asked, concept) && Whole.IsPagesTab && Whole.Pages.IsLoading)
            {
                Whole.ConceptPagesFailed();   // a refusal, or a read that threw, is the failure line with Try again
            }
        }
    }

    // False once a newer read for the tab began or another concept was opened.
    private bool IsNewestPagesRead(int asked, string concept) => asked == _pagesRead && string.Equals(OpenedConceptId, concept, StringComparison.Ordinal);
}
