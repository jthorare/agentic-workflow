using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>The card of an issue that another source made (<see cref="BoardLinearProjectSync"/>, continued; issue 5983).</summary>
internal sealed partial class BoardLinearProjectSync
{
    // why: the board is read again only when it has a card that another source made
    private async ValueTask<Result<BoardCardId>> Standing(SyncTarget target, BoardCardSource source, string? identifier, CancellationToken cancellationToken)
    {
        var derived = BoardCardIds.For(target.Board.Id, source);
        return target.Existing.ContainsKey(derived) || !target.Existing.Values.Any(static c => c.Source?.Kind != BoardCardSource.Linear)
            ? derived
            : await BoardCardStanding.Of(views, target.Board.Id, source, IssueKeyOf(identifier), cancellationToken).ConfigureAwait(false);
    }

    private static string? IssueKeyOf(string? identifier) => string.IsNullOrWhiteSpace(identifier) ? null : SafeText.Line(SafeText.Escape(identifier), 40);

    // why: the column of a card a person made is theirs until the issue is finished; null when the sync's own column counts
    private static string? KeptColumn(SyncTarget target, BoardCardSource source, LinearIssueRow issue, BoardCardRow? current) =>
        current is not null && current.Id != BoardCardIds.For(target.Board.Id, source) && !ContextClosedIssueIndex.IsLinearClosed(issue.Fields.StateType)
            ? current.Column
            : null;

    // a hands-off or archived card: nothing to do, but a card another source made gets the issue's id recorded (BoardCards.WriteStanding)
    private async ValueTask<Result<IssueOutcome>> LeaveAlone(SyncTarget target, BoardCardSource source, LinearIssueRow issue, BoardCardRow current, CancellationToken cancellationToken)
    {
        if (current.Id == BoardCardIds.For(target.Board.Id, source))
        {
            return IssueOutcome.Skip();
        }

        var upsert = Wanted(target.Board.Id, source, new IssueText(issue.Title, issue.Fields.Identifier, issue.Key.Value), current.Column);
        var written = await cards.Upsert(upsert, cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : IssueOutcome.Skip();
    }

    // adds the issue's card or updates it; no column at all for a kept card, so a move made while this sync runs stays
    private async ValueTask<Result<IssueOutcome>> Write(SyncTarget target, BoardCardSource source, LinearIssueRow issue, (string Column, BoardCardRow? Current) at, CancellationToken cancellationToken)
    {
        var kept = KeptColumn(target, source, issue, at.Current);
        var column = kept ?? at.Column;
        var upsert = Wanted(target.Board.Id, source, new IssueText(issue.Title, issue.Fields.Identifier, issue.Key.Value), column);
        return at.Current is { } current
            ? await UpdateExisting(current.Id, upsert, kept is null ? column : null, cancellationToken).ConfigureAwait(false)
            : await AddNew(upsert, cancellationToken).ConfigureAwait(false);
    }
}
