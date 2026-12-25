using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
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
        return target.Existing.ContainsKey(derived) || !target.Existing.Values.Any(static c => c.Source?.Kind != BoardCardSource.Linear && c.IssueKey is not null)
            ? derived
            : await BoardCardStanding.Of(views, target.Board.Id, source, IssueKeyOf(identifier), cancellationToken).ConfigureAwait(false);
    }

    private static string? IssueKeyOf(string? identifier) => string.IsNullOrWhiteSpace(identifier) ? null : SafeText.Line(SafeText.Escape(identifier), 40);

    // why: the column of a card a person made is theirs until the issue is finished; null when the sync's own column counts
    private static string? KeptColumn(SyncTarget target, BoardCardSource source, LinearIssueRow issue, BoardCardRow? current) =>
        current is not null && current.Id != BoardCardIds.For(target.Board.Id, source) && !BoardLinearColumnMap.Finished(issue.Fields.StateType)
            ? current.Column
            : null;
}
