using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>Links PRs, evidence, runs, sessions, or branches onto Sindri board cards for workflow nodes under <see cref="ICardAutomationGate"/> (issue #5527). A link that vouches for a commit needs a workflow the owner turned on.</summary>
/// <param name="cards">Board cards port.</param>
/// <param name="callers">Caller context accessor.</param>
/// <param name="cardGate">Per-card automation gate.</param>
/// <param name="authority">Whether the owner turned the workflow on.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class WorkflowBoardCardLinker(IBoardCards cards, ICallerContextAccessor callers, ICardAutomationGate cardGate, OwnerWorkflowAuthority authority)
{
    /// <summary>Links onto a card when its automation gate permits.</summary>
    public async ValueTask<Result<BoardCardLinkedResult>> Link(BoardCardToLink link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);

        // why here and not on the spec: a '{{...}}' has its value only now
        if (link.Kind == BoardCardLinkKind.Evidence && OwnerOnlySteps.IsReserved(link.Reference))
        {
            var allowed = await authority.Allowed(link.Run, "a link that vouches for a commit", cancellationToken).ConfigureAwait(false);
            if (allowed.IsError)
            {
                return allowed.Error;
            }
        }

        return await cardGate.Automated(
            link.Card,
            async (card, ct) =>
            {
                using var entered = callers.EnterService("workflow");
                var linked = await cards.Link(new BoardCardLinking(card.Id, link.Kind, link.Reference, link.Primary, link.From, card.Version), ct).ConfigureAwait(false);
                return linked.IsError
                    ? Results.Failure<BoardCardLinkedResult>(linked.Error)
                    : Results.Success(new BoardCardLinkedResult(linked.Value.Card.Id, linked.Value.Card.Version, linked.Value.Card.PrimaryPr, linked.Value.Changed));
            },
            cancellationToken).ConfigureAwait(false);
    }
}
