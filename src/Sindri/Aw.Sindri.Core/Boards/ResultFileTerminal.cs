using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// A skill session that waits for its owner is read again from its result file at the next turn end, and an agent that is only
/// answered in its terminal prints a final result without rewriting that file (issue 5895). So every line typed into such a
/// session, an answer or a card reply, ends by naming the file.
/// </summary>
/// <param name="inner">The terminal that types.</param>
/// <param name="ledger">Reads the session's last 'launch.owner-waiting'.</param>
/// <param name="events">Reads its payload.</param>
public sealed class ResultFileTerminal(ICardReplyTerminal inner, ILedgerReader ledger, EventFactory events) : ICardReplyTerminal
{
    /// <inheritdoc/>
    public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken) => inner.Input(launch, cancellationToken);

    /// <inheritdoc/>
    public ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) => inner.HasEmptyBox(launch, cancellationToken);

    /// <inheritdoc/>
    public ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) => inner.HasDrawn(launch, cancellationToken);

    // why: the added words stand behind the line, and the box is searched for the line's start
    /// <inheritdoc/>
    public ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) => inner.Holds(launch, line, cancellationToken);

    // A column skill is a command for the card's own agent, never an answer to a workflow step.
    /// <inheritdoc/>
    public ValueTask<CardReplySend> SendCodexSkill(LaunchId launch, string line, CancellationToken cancellationToken) =>
        inner.SendCodexSkill(launch, line, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken)
    {
        var waited = await ledger.LatestByKeyPrefix($"launch.owner-waiting:{launch.Value}:", cancellationToken).ConfigureAwait(false);
        if (waited.IsError)
        {
            return CardReplySend.Refused;
        }

        // why: a slash command is typed alone: what follows it would be its argument
        if (waited.Value is not { } recorded || line.StartsWith('/'))
        {
            return await inner.Send(launch, line, cancellationToken).ConfigureAwait(false);
        }

        var payload = events.Payload<LaunchOwnerWaiting>(recorded);
        if (payload.IsError)
        {
            return CardReplySend.Refused;
        }

        // why: one line, since a line break typed into an agent's input box submits it early
        return await inner.Send(launch, $"{line} Then overwrite {payload.Value.ResultPath} with your final result JSON, without a \"waiting\" key.", cancellationToken).ConfigureAwait(false);
    }
}
