using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>Types a card's message into an agent's terminal: every message and reply of a card goes through here.</summary>
internal sealed class CardTerminal(ICardReplyTerminal terminal, CardReplyTargets targets, CardWakeTurns turns)
{
    /// <summary>Whether the agent's input box can be seen and is empty. An empty box also ends the wait for a text that stood there without Enter.</summary>
    internal async ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken)
    {
        var empty = await terminal.HasEmptyBox(launch, cancellationToken).ConfigureAwait(false);
        if (empty)
        {
            turns.Unentered(launch, holds: false);
        }

        return empty;
    }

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
        if (typed == CardReplySend.NotEntered)
        {
            turns.Unentered(launch, holds: true);
            return (typed, SindriErrors.WakeNotEntered.With(CardReplyRefusals.NotEntered));
        }

        return CardReplyRefusals.Reason(typed) is { } reason
            ? (CardReplySend.Refused, SindriErrors.InvalidInput.With(reason))
            : (typed, SindriErrors.InvalidInput.With("The agent's terminal took no input."));
    }
}
