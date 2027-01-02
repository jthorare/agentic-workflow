using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Sets what one card's proof has to show. An agent, the Mate and a paired device are refused: each could let its own work through.</summary>
/// <param name="callers">The caller.</param>
/// <param name="cards">The cards.</param>
/// <param name="targets">The pull request's newest commit.</param>
/// <param name="gate">The card's lock.</param>
/// <param name="ledger">Records it.</param>
internal sealed class SetCardProofPolicyService(ICallerContextAccessor callers, IBoardCards cards, ProofTargets targets, ICardAutomationGate gate,
    BoardProofLedger ledger)
    : IService<SetCardProofPolicyRequest, SetCardProofPolicyResponse>
{
    public async ValueTask<Result<SetCardProofPolicyResponse>> Handle(SetCardProofPolicyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "setting what a card's proof has to show") is { } refused)
        {
            return refused;
        }

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (request.Mode != ProofPolicyMode.Exempt)
        {
            return request.Head is null
                ? await Keep(request.Card, new CardProofPolicy(request.Mode, reason), cancellationToken).ConfigureAwait(false)
                : SindriErrors.InvalidInput.With("only an exemption names a commit");
        }

        var target = await targets.Find(request.Card, request.Head, cancellationToken).ConfigureAwait(false);
        return target.IsError ? target.Error
            : await Keep(request.Card, new CardProofPolicy(request.Mode, reason, target.Value.Head), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SetCardProofPolicyResponse>> Keep(string typed, CardProofPolicy policy, CancellationToken cancellationToken)
    {
        if (!policy.IsValid())
        {
            return SindriErrors.InvalidInput.With(
                $"a reason is one line of at most {CardProofPolicy.MaxReason} characters, "
                    + $"and an exemption needs one of at least {CardProofPolicy.MinExemptReason}");
        }

        var card = await ProofCards.Find(cards, typed, cancellationToken).ConfigureAwait(false);
        return card.IsError ? card.Error
            // why the owner's side of the lock: a hands-off card can still get a policy
            : await gate.Owner(card.Value.Id, ct => Write(card.Value, policy, ct), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SetCardProofPolicyResponse>> Write(BoardCardRow card, CardProofPolicy policy, CancellationToken cancellationToken)
    {
        var actor = callers.Current?.Actor ?? string.Empty;
        var payload = new BoardCardProofPolicySet(card.Id, policy.Mode, card.ProofPolicy?.Mode, policy.Reason, policy.ExemptHead, actor);
        var written = await ledger.Append(EventTypes.BoardCardProofPolicySet, card.Id.Value, payload, cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : new SetCardProofPolicyResponse(card.Id, policy with { SetBy = actor });
    }
}
