using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Adds a Linear triage issue onto the dedicated Triage board so column-bound workflows can run on it.</summary>
public interface ITriageBoardIntake
{
    /// <summary>Finds or creates the non-archived 'Triage' board (with Auto-move on), upserts a card for <paramref name="issue"/>, links its Linear URL, and dispatches matching 'enter' column bindings for a newly added card.</summary>
    /// <param name="issue">The Linear issue to place on the Triage board.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The target board, card, column, and any first dispatched workflow run; or why the write was refused.</returns>
    public ValueTask<Result<TriageBoardCardAdded>> AddIssue(TriageBoardIssue issue, CancellationToken cancellationToken);
}
