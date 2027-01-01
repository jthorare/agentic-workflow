using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>Links a PR, evidence path, run, session, or branch onto a board card for a workflow under <see cref="ICardAutomationGate"/> so hands-off cards refuse automated links with SND-BOARD-003.</summary>
/// <param name="cards">The card writer.</param>
/// <param name="callers">Enters 'service:workflow'.</param>
/// <param name="cardGate">Per-card automation lock guarding hands-off cards.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class WorkflowBoardCardLinker(IBoardCards cards, ICallerContextAccessor callers, ICardAutomationGate cardGate)
{
    public ValueTask<Result<BoardCardLinkedResult>> Link(BoardCardToLink link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        return cardGate.Automated(
            link.Card,
            async (card, ct) =>
            {
                using var entered = callers.EnterService("workflow");
                var linked = await cards.Link(new BoardCardLinking(card.Id, link.Kind, link.Reference, link.Primary, link.From, card.Version), ct).ConfigureAwait(false);
                return linked.IsError
                    ? Results.Failure<BoardCardLinkedResult>(linked.Error)
                    : Results.Success(new BoardCardLinkedResult(linked.Value.Card.Id, linked.Value.Card.Version, linked.Value.Card.PrimaryPr, linked.Value.Changed));
            },
            cancellationToken);
    }
}
