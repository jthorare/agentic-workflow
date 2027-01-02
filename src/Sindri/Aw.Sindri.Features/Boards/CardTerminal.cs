using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Features.Boards;

/// <summary>Types a card's message into an agent's terminal: every message and reply of a card goes through here.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardTerminal(ICardReplyTerminal terminal, CardReplyTargets targets)
{
    /// <summary>Whether the agent's input box can be seen and is empty.</summary>
    internal ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) => terminal.HasEmptyBox(launch, cancellationToken);

    /// <summary>Whether the agent has drawn its input box or a question.</summary>
    internal ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) => terminal.HasDrawn(launch, cancellationToken);

    /// <summary>Whether a typed line still stands in the agent's input box.</summary>
    internal ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) => terminal.Holds(launch, line, cancellationToken);

    /// <summary>Types one line and Enter after a final check of the agent's ability to take the line.</summary>
    internal async ValueTask<(CardReplySend Sent, Error? Why)> Send(
        LaunchId launch, string line, CancellationToken cancellationToken, bool columnSkill = false)
    {
        // why: such an agent may sit at a question, and the Enter after a message would answer it (issue 6916)
        var silent = await targets.TerminalOnly(launch, cancellationToken, sending: true, columnSkill: columnSkill).ConfigureAwait(false);
        if (silent.IsError || silent.Value)
        {
            return (CardReplySend.Refused, silent.IsError ? silent.Error : SindriErrors.InvalidInput.With(CardWakeSentences.TerminalOnly));
        }

        var typed = await terminal.Send(launch, line, cancellationToken).ConfigureAwait(false);
        return CardReplyRefusals.Reason(typed) is { } reason
            ? (CardReplySend.Refused, SindriErrors.InvalidInput.With(reason))
            : (typed, SindriErrors.InvalidInput.With("The agent's terminal took no input."));
    }
}
