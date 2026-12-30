using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The workflow runs bound or linked to each card, in the order the workflow-runs view lists them. Test runs and runs bound or linked to no card are not in it.</summary>
/// <param name="byCard">The runs by card id.</param>
/// <param name="stepsByCard">Per-card ids of ended called runs that count as steps of a caller on that same card and are left out of <see cref="Shown"/>.</param>
/// <param name="linkedCardsByRun">Cards explicitly holding a run link in board card history, keyed by run id.</param>
internal sealed class CardRunLookup(
    Dictionary<string, List<WorkflowRunRow>> byCard,
    Dictionary<string, HashSet<string>>? stepsByCard = null,
    IReadOnlyDictionary<string, List<string>>? linkedCardsByRun = null)
{
    /// <summary>The runs of one card.</summary>
    /// <param name="card">The card's id.</param>
    /// <returns>The runs; none when no run is bound or linked to the card.</returns>
    internal IReadOnlyList<WorkflowRunRow> Of(string card) => byCard.TryGetValue(card, out var runs) ? runs : [];

    /// <summary>The runs of one card that can be shown as the card's latest run.</summary>
    /// <param name="card">The card's id.</param>
    /// <returns>The runs, leaving out ended called runs that finished while their caller on the same card ran.</returns>
    internal IEnumerable<WorkflowRunRow> Shown(string card) =>
        stepsByCard is not null && stepsByCard.TryGetValue(card, out var hidden)
            ? Of(card).Where(r => !hidden.Contains(r.Id.Value))
            : Of(card);

    /// <summary>The cards that hold an explicit run link to <paramref name="runId"/>.</summary>
    /// <param name="runId">The run's id.</param>
    /// <returns>The card ids; empty when none hold a link to it.</returns>
    internal IReadOnlyList<string> LinkedCardsOf(string runId) =>
        linkedCardsByRun is not null && linkedCardsByRun.TryGetValue(runId, out var cards) ? cards : [];
}
