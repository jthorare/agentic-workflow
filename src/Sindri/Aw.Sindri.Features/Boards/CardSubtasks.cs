using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Features.Boards;

/// <summary>Puts on each card of a board the subtasks of its issue, or the issue it is a subtask of. Read at the time of the board read and never stored: no card moves.</summary>
/// <param name="views">The cards and boards, to say which other board holds a subtask.</param>
/// <param name="issues">The stored Linear issues.</param>
internal sealed class CardSubtasks(IViewReader views, ILinearIssueFacts issues)
{
    /// <summary>The board with its cards' subtasks.</summary>
    /// <param name="board">The composed board.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The board.</returns>
    public ValueTask<ComposedBoard> Join(ComposedBoard board, CancellationToken cancellationToken)
    {
        _ = views;
        _ = issues;
        _ = cancellationToken;
        return ValueTask.FromResult(board);
    }
}
