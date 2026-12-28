using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>Hands one claimed reply to its destination.</summary>
internal sealed class CardReplySender(QuestionDelivery questions, CardTerminal terminal)
{
    /// <summary>Sends once. Sent and Refused are proven; Unknown keeps the reservation. A Refused send names why.</summary>
    internal async ValueTask<(CardReplySend Sent, Error? Why)> Send(CardReplyTarget target, string text, string by)
    {
        // why: once claimed, a client that hangs up must not turn a delivery into an unknown one
        if (target.Answer is not { } answer)
        {
            return target.Terminal is { } launch
                ? await terminal.Send(launch, text, CancellationToken.None).ConfigureAwait(false)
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

    // the errors that prove the workflow took nothing, or that the answer stands unsent in the agent's box
    private static readonly HashSet<string> _refusals = new(StringComparer.Ordinal)
    {
        SindriErrors.InvalidInput.Code, SindriErrors.GraphNotWaiting.Code, SindriErrors.GraphRunEnded.Code,
        SindriErrors.HomeDecisionClosed.Code, SindriErrors.HomeAskSuperseded.Code, SindriErrors.NotRunning.Code,
        SindriErrors.WakeNotEntered.Code,
    };
}
