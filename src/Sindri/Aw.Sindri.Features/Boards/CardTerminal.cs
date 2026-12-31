using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>Types a card's message into an agent's terminal: every message and reply of a card goes through here.</summary>
internal sealed class CardTerminal(ICardReplyTerminal terminal, CardReplyTargets targets)
{
    /// <summary>Whether the agent's input box can be seen and is empty.</summary>
    internal ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) => terminal.HasEmptyBox(launch, cancellationToken);

    /// <summary>Whether the agent has drawn its input box or a question.</summary>
    internal ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) => terminal.HasDrawn(launch, cancellationToken);

    /// <summary>Whether a typed line still stands in the agent's input box.</summary>
    internal ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) => terminal.Holds(launch, line, cancellationToken);

    /// <summary>Only a column skill can use the checked Codex prompt. Ordinary wakes keep the reply rules.</summary>
    internal async ValueTask<CardReplySend> SendWake(LaunchId launch, CardWake wake, CancellationToken cancellationToken)
    {
        var line = wake.Payload;
        if (!CardColumnLines.Is(wake))
        {
            return (await Send(launch, line, cancellationToken).ConfigureAwait(false)).Sent;
        }

        var row = await targets.Row(launch, cancellationToken).ConfigureAwait(false);
        if (row.IsError || row.Value is not { Live: true } agent || !string.IsNullOrEmpty(agent.Step.Run)
            || !CardAgents.Runs(agent.Target.Value, line))
        {
            return CardReplySend.Refused;
        }

        if (!CardAgents.LiveCodex(agent))
        {
            return (await Send(launch, line, cancellationToken).ConfigureAwait(false)).Sent;
        }

        var typed = await terminal.SendCodexSkill(launch, line, cancellationToken).ConfigureAwait(false);
        return CardReplyRefusals.Reason(typed) is null ? typed : CardReplySend.Refused;
    }

    /// <summary>Types one line and Enter. An agent that can't report the end of its turn gets nothing typed, and the reason is named.</summary>
    internal async ValueTask<(CardReplySend Sent, Error? Why)> Send(LaunchId launch, string line, CancellationToken cancellationToken)
    {
        // why: such an agent may sit at a question, and the Enter after a message would answer it (issue 6916)
        var silent = await targets.TerminalOnly(launch, cancellationToken).ConfigureAwait(false);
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
