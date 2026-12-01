using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>
/// An opened concept's Map tab (<see cref="ContextPageViewModel"/>, continued; #4830): the tab reads the concept with <c lang="text">tab=map</c>, the server's cut of the concept's nodes,
/// for the canvas alone; the member list stays the answer on the stage.
/// </summary>
internal sealed partial class ContextPageViewModel
{
    private int _mapRead;   // the newest read for the Map tab: an older answer that lands later is dropped

    /// <summary>Gets the newest read for the Map tab; complete when none runs.</summary>
    internal Task ConceptMapRead { get; private set; } = Task.CompletedTask;

    // Registered once with the whole map's other events.
    private void InitConceptMap() => Whole.ConceptMapRequested += (_, _) => ConceptMapRead = ReadConceptMap(CancellationToken.None);

    // The concept's cut map: a read that failed or came back without a cut is the failure line with Try again.
    internal async Task ReadConceptMap(CancellationToken cancellationToken)
    {
        if (Ports.ApiUrl() is not { } api || OpenedConceptId is not { } concept)
        {
            return;
        }

        var asked = ++_mapRead;
        var answered = false;
        try
        {
            var read = await Ports.Api.WholeMap(api, new WholeMapQuery("nodes", Area: null, [], MapVersion: null, Draft: false, Repo: _repo, Concept: concept, ConceptTab: "map"), cancellationToken).ConfigureAwait(true);
            if (read.IsSuccess && IsNewestMapRead(asked, concept))
            {
                answered = true;
                Whole.DrawConceptMap(read.Value);
            }
        }
        finally
        {
            if (!answered && IsNewestMapRead(asked, concept))
            {
                Whole.ConceptMapFailed();   // a refusal, or a read that threw
            }
        }
    }

    // False once a newer read for the tab began or another concept was opened.
    private bool IsNewestMapRead(int asked, string concept) => asked == _mapRead && string.Equals(OpenedConceptId, concept, StringComparison.Ordinal);
}
