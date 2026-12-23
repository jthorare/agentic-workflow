using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The workflow runs bound to each card, in the order the workflow-runs view lists them. Test runs and runs bound to no card are not in it.</summary>
/// <param name="byCard">The runs by card id.</param>
internal sealed class CardRunLookup(Dictionary<string, List<WorkflowRunRow>> byCard)
{
    /// <summary>The runs of one card.</summary>
    /// <param name="card">The card's id.</param>
    /// <returns>The runs; none when no run is bound to the card.</returns>
    internal IReadOnlyList<WorkflowRunRow> Of(string card) => byCard.TryGetValue(card, out var runs) ? runs : [];
}
