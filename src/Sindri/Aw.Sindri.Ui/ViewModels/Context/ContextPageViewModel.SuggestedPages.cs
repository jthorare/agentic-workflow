using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The "N new suggested pages" line on the concept cards (<see cref="ContextPageViewModel"/>, continued; pages spec §3.5).</summary>
internal sealed partial class ContextPageViewModel
{
    // The cards' "N new suggested pages" (pages spec §3.5): the seen store is read, pruned and written back in one change; without the preferences port there is no line.
    private async Task<IReadOnlyDictionary<string, int>?> ReadSuggestedSeen(ContextConceptsView view, CancellationToken cancellationToken)
    {
        if (Ports.Prefs is not { } prefs)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        SuggestedPagesSeen.Reading? reading = null;
        await prefs.Update(p =>
        {
            reading = SuggestedPagesSeen.Read(p.SeenPages, _repo ?? string.Empty, view.Concepts ?? []);
            return p with { SeenPages = reading.Seen };
        }).ConfigureAwait(true);
        return reading?.New;
    }

    // The concept's Pages section showed pages (Whole.PagesShown: the Pages tab of the concept's list, or a Why drill; never a read of the concept alone, #4274, #4642): only the suggested
    // rows it draws count as seen, the first 20 until Show all raises PagesShown again for the rest. The card keeps the count of its own keys still unseen, set once the store holds the keys.
    private async Task MarkSuggestedSeen(string conceptId)
    {
        if (Concepts.IsPartial || Ports.Prefs is not { } prefs || Concepts.Find(conceptId) is not { } tile)   // nothing is marked before the counts are worked out
        {
            return;
        }

        var key = SuggestedPagesSeen.KeyOf(_repo ?? string.Empty, conceptId);
        var drawn = Whole.Pages.DrawnSuggestedKeys;   // read here: the preferences queue runs the change later, off the UI thread
        var unseen = tile.NewSuggested;
        await prefs.Update(p =>
        {
            var seen = SuggestedPagesSeen.Opened(p.SeenPages, key, drawn);
            unseen = SuggestedPagesSeen.Unseen(seen, key, tile.SuggestedPages);
            return p with { SeenPages = seen };
        }).ConfigureAwait(true);
        Concepts.SetNewSuggested(conceptId, unseen);
    }
}
