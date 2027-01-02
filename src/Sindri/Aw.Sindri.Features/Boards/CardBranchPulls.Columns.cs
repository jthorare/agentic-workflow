using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A pull request that moves its card to 'In Review' sends that column's skill (issue 6782; <see cref="CardBranchPulls"/>, continued).</summary>
internal sealed partial class CardBranchPulls
{
    // why after the card was shown: the move is made under the card's lock, and the dispatcher takes that lock itself
    private async ValueTask SendColumnSkill(BoardCardId card, string before, string pr, CancellationToken cancellationToken)
    {
        var now = await gate.Automated(card, static (row, _) => ValueTask.FromResult(Results.Success(row)), cancellationToken).ConfigureAwait(false);
        if (now.IsError)
        {
            Refused(log, card.Value, pr, now.Error.Code);
            return;
        }

        var column = now.Value.Column;
        if (string.Equals(column, before, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(column, DefaultBoard.InReview, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var entered = new BoardBindingTransition(card, now.Value.Version, BoardBindingRules.EventEnter, before, column) { SkillsOnly = true };
        var sent = await columns.DispatchTransition(entered, cancellationToken).ConfigureAwait(false);
        if (sent.IsError)
        {
            Refused(log, card.Value, pr, sent.Error.Code);
        }
    }
}
