using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

internal sealed partial class CardAgentStarts
{
    // switches the card's own agent, model or effort, or allows a person's bare Start press to pick another when handing off an unresumable step (issue 5696)
    private async ValueTask<Result<CardAgentTold?>?> Choose(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var decided = await TakeChoice(card, message, cancellationToken).ConfigureAwait(false);
        if (decided is not { IsError: true } failed || first is null || !CardWakeSentences.IsPress(message) || !string.Equals(failed.Error.Code, SindriErrors.WakeNotBuilt.Code, StringComparison.Ordinal))
        {
            return decided;
        }

        var handoff = await resume.StepHandoff(card, gate, cancellationToken).ConfigureAwait(false);
        if (handoff.IsError || !handoff.Value)
        {
            return handoff.IsError ? (Result<CardAgentTold?>)handoff.Error : decided;
        }

        var allowed = await first.Choosable(card, message, cancellationToken, pressed: true).ConfigureAwait(false);
        return allowed.IsError ? (Result<CardAgentTold?>)allowed.Error : null;
    }

    private async ValueTask<Result<CardAgentTold?>?> TakeChoice(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        if (message.Agent is null && message.Model is null && message.Effort is null)
        {
            return null;
        }

        if (swap is not null)
        {
            return await swap.Take(card, message, scrubber.Scrub, cancellationToken).ConfigureAwait(false);
        }

        return first is not null && await first.Choosable(card, message, cancellationToken).ConfigureAwait(false) is { IsError: true } refused ? (Result<CardAgentTold?>)refused.Error : null;
    }
}
