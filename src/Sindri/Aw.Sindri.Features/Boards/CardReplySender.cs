using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>Hands one claimed reply to its destination.</summary>
internal sealed class CardReplySender(QuestionDelivery questions, ICardReplyTerminal terminal)
{
    /// <summary>Sends once. Sent and Refused are proven; Unknown keeps the reservation. A Refused send names why.</summary>
    internal async ValueTask<(CardReplySend Sent, Error? Why)> Send(CardReplyTarget target, string text, string by)
    {
        // why: once claimed, a client that hangs up must not turn a delivery into an unknown one
        if (target.Answer is not { } answer)
        {
            return target.Terminal is { } launch
                ? await Type(launch, text).ConfigureAwait(false)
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

    private async ValueTask<(CardReplySend Sent, Error? Why)> Type(LaunchId launch, string text)
    {
        var typed = await terminal.Send(launch, text, CancellationToken.None).ConfigureAwait(false);
        return typed == CardReplySend.Asking
            ? (CardReplySend.Refused, SindriErrors.InvalidInput.With("The agent is asking you to pick an option. Open its terminal to answer."))
            : (typed, SindriErrors.InvalidInput.With("The agent's terminal took no input."));
    }

    // the errors that prove the workflow took nothing
    private static readonly HashSet<string> _refusals = new(StringComparer.Ordinal)
    {
        SindriErrors.InvalidInput.Code, SindriErrors.GraphNotWaiting.Code, SindriErrors.GraphRunEnded.Code,
        SindriErrors.HomeDecisionClosed.Code, SindriErrors.HomeAskSuperseded.Code, SindriErrors.NotRunning.Code,
    };
}
