using Aw.Kernel;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>A typed name means one thing (#4434): the exact read first, then, when it finds no item of that name but offers choices, the ranked search over the ready whole map.</summary>
internal sealed partial class ContextPageViewModel
{
    private const string NoNodeCode = "SND-CONTEXT-003";

    // True when the ranked matches are on the page. A read that found its item, a question, a map that is not ready, a search that fails
    // and a search with no hits all return false: the exact read's own answer (with "Did you mean") draws as before.
    private async Task<bool> ShowRankedMatches(Uri api, Result<LensesView> exact, (bool FromQuestion, int Generation) read, CancellationToken cancellationToken)
    {
        if (read.FromQuestion || !exact.IsError || !string.Equals(exact.Error.Code, NoNodeCode, StringComparison.Ordinal) || Suggestions(exact.Error).Count == 0 || !Whole.IsReady)
        {
            return false;
        }

        var hits = await RankedSearch.Search(AnchorText, cancellationToken).ConfigureAwait(true);
        if (hits.Count == 0 || read.Generation != _generation)
        {
            return false;
        }

        Show(view: null, choices: []);
        await ZoomIntoWhole(api, hits, cancellationToken).ConfigureAwait(true);
        Refresh();
        return true;
    }
}
