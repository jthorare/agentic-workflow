using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;

namespace Aw.Sindri.Features.WaitingNotice;

/// <summary>
/// The board a waiting row is on: that of the card the row's run is linked to, else of the card whose column started the run. A row of no run, and a run
/// of no card, are on no board. A board that can't be read names none: the row is still told.
/// </summary>
/// <param name="views">The board views.</param>
/// <param name="runs">The runs, for the card that started one.</param>
internal sealed class WaitingBoards(IViewReader views, IWorkflowRunStore runs)
{
    public async ValueTask<WaitingCard?> Of(NeedsYouRow row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Subject.Kind != SubjectKind.WorkflowRun || RunOf(row.Subject.Id) is not { } run)
        {
            return null;
        }

        var card = await Linked(run, cancellationToken).ConfigureAwait(false) ?? await Starter(run, cancellationToken).ConfigureAwait(false);
        if (card is not { } id)
        {
            return null;
        }

        var found = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is not { Archived: false, Removed: false } onBoard)
        {
            return null;
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, onBoard.Board.Value, cancellationToken).ConfigureAwait(false);
        return board.IsError || board.Value is not { Archived: false } on ? null : new WaitingCard(id, onBoard.Title, onBoard.Board, on.Name);
    }

    // the subject writes the run id's '@' as '.', and a slug holds no '.'
    private static WorkflowRunId? RunOf(SubjectId subject)
    {
        var dot = subject.Value.IndexOf('.', StringComparison.Ordinal);
        return dot > 0 && WorkflowRunId.TryFrom(string.Concat(subject.Value.AsSpan(0, dot), "@", subject.Value.AsSpan(dot + 1)), out var run) ? run : null;
    }

    private async ValueTask<BoardCardId?> Linked(WorkflowRunId run, CancellationToken cancellationToken)
    {
        if (BoardCardTarget.Of(BoardCardLinkKind.Run, run.Value) is not { } target)
        {
            return null;
        }

        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, target, cancellationToken).ConfigureAwait(false);
        return lines.IsError ? null : lines.Value.Where(static l => l.IsHold()).OrderByDescending(static l => l.Sequence).Select(static l => (BoardCardId?)l.Card).FirstOrDefault();
    }

    private async ValueTask<BoardCardId?> Starter(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var found = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        return found.IsError ? null : BoardRunOrigin.Card(found.Value.Trigger);
    }
}
