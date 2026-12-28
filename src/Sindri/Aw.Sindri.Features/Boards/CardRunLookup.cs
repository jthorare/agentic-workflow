using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The workflow runs bound to each card, in the order the workflow-runs view lists them. Test runs and runs bound to no card are not in it.</summary>
/// <param name="byCard">The runs by card id.</param>
/// <param name="steps">Ids of ended called runs that count as steps of their caller and are left out of <see cref="Shown"/>.</param>
internal sealed class CardRunLookup(Dictionary<string, List<WorkflowRunRow>> byCard, HashSet<string>? steps = null)
{
    /// <summary>The runs of one card.</summary>
    /// <param name="card">The card's id.</param>
    /// <returns>The runs; none when no run is bound to the card.</returns>
    internal IReadOnlyList<WorkflowRunRow> Of(string card) => byCard.TryGetValue(card, out var runs) ? runs : [];

    /// <summary>The runs of one card that can be shown as the card's latest run.</summary>
    /// <param name="card">The card's id.</param>
    /// <returns>The runs, leaving out ended called runs that finished while their caller ran.</returns>
    internal IEnumerable<WorkflowRunRow> Shown(string card) => Of(card).Where(r => steps?.Contains(r.Id.Value) != true);
}
