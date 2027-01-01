using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Features.Boards;

/// <summary>Hands one claimed reply to its destination.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardReplySender(QuestionDelivery questions, CardTerminal terminal, CardBriefing? briefing = null)
{
    /// <summary>Sends once. Sent and Refused are proven; Unknown keeps the reservation. A Refused send names why.</summary>
    internal async ValueTask<(CardReplySend Sent, Error? Why)> Send(BoardCardDetail card, CardReplyTarget target, string text, string by)
    {
        // why: once claimed, a client that hangs up must not turn a delivery into an unknown one
        if (target.Answer is not { } answer)
        {
            return target.Terminal is { } launch
                ? await Typed(card, launch, text).ConfigureAwait(false)
                : (CardReplySend.Refused, SindriErrors.InvalidInput.With("The reply has no destination."));
        }

        var choice = target.Choices.Contains(text, StringComparer.Ordinal) ? text : null;
        var delivered = await questions.Deliver(answer with { Text = choice is null ? text : null, Choice = choice, By = by }, target.QuestionSequence, CancellationToken.None).ConfigureAwait(false);
        if (delivered.IsSuccess)
        {
            return (CardReplySend.Sent, null);
        }

        return _refusals.Contains(delivered.Error.Code) ? (CardReplySend.Refused, delivered.Error) : (CardReplySend.Unknown, delivered.Error);
    }

    private async ValueTask<(CardReplySend Sent, Error? Why)> Typed(BoardCardDetail card, LaunchId launch, string text)
    {
        if (briefing is null)
        {
            return await terminal.Send(launch, text, CancellationToken.None).ConfigureAwait(false);
        }

        var brief = briefing.Put(launch, text, await briefing.ForText(card.Card.Id, launch, CancellationToken.None).ConfigureAwait(false));
        var typed = await terminal.Send(launch, text, CancellationToken.None).ConfigureAwait(false);
        if (typed.Sent is CardReplySend.Sent or CardReplySend.Unchecked)
        {
            await briefing.Went(card.Card.Id, launch, brief).ConfigureAwait(false);
        }
        else if (typed.Sent is CardReplySend.Refused or CardReplySend.Asking)
        {
            briefing.Refused(launch, text, brief);
        }

        return typed;
    }

    // the errors that prove the workflow took nothing
    private static readonly HashSet<string> _refusals = new(StringComparer.Ordinal)
    {
        SindriErrors.InvalidInput.Code, SindriErrors.GraphNotWaiting.Code, SindriErrors.GraphRunEnded.Code,
        SindriErrors.HomeDecisionClosed.Code, SindriErrors.HomeAskSuperseded.Code, SindriErrors.NotRunning.Code,
    };
}
