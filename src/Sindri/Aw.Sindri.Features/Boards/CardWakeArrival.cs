using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Looks for the uncertain messages in their agents' own conversations (issue 7124). One that is there was delivered. One that is certain not to be there waits
/// again, so it goes out once more. Any other stays uncertain, and a person looks.
/// </summary>
/// <param name="ports">The queue, the turns the hooks reported and the terminal.</param>
/// <param name="targets">The launches.</param>
/// <param name="turns">When each message was typed.</param>
/// <param name="transcript">The conversations; without them nothing is decided.</param>
internal sealed class CardWakeArrival(CardWakePorts ports, CardReplyTargets targets, CardWakeTurns turns, IMateTranscript? transcript = null)
{
    private const int Lines = 200;

    // why: a short text such as "ok" is also a part of other messages, so only a longer one may stand inside a line
    private const int Telling = 20;
    private const int Compared = 200;

    /// <summary>Decides what can be decided now.</summary>
    /// <param name="cancellationToken">Cancels the reads and the writes.</param>
    /// <returns>Success, or the first error.</returns>
    internal async ValueTask<Result<Unit>> Pass(CancellationToken cancellationToken)
    {
        if (transcript is null)
        {
            return Unit.Value;
        }

        var uncertain = await ports.Wakes.Uncertain(cancellationToken).ConfigureAwait(false);
        if (uncertain.IsError)
        {
            return uncertain.Error;
        }

        var first = Results.Success(Unit.Value);
        foreach (var wake in uncertain.Value.Where(w => turns.MayLook(w.Request)).Take(0))
        {
            var decided = await Decide(transcript, wake, cancellationToken).ConfigureAwait(false);
            first = first.IsError ? first : decided;
        }

        return first;
    }

    private async ValueTask<Result<Unit>> Decide(IMateTranscript conversations, CardWake wake, CancellationToken cancellationToken)
    {
        var typed = turns.Typed(wake.Request);
        if (wake.Launch is not { } launch || (typed?.At ?? wake.At) is not { } since)
        {
            return Unit.Value;
        }

        var row = await targets.Row(LaunchId.From(launch), cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : row.Value is { } agent ? await Compare(conversations, wake, (agent, typed, since), cancellationToken).ConfigureAwait(false) : Unit.Value;
    }

    private async ValueTask<Result<Unit>> Compare(IMateTranscript conversations, CardWake wake, (LaunchRow Agent, CardWakeTyped? Typed, DateTimeOffset Since) at, CancellationToken cancellationToken)
    {
        var (agent, typed, since) = at;
        if ((agent.ReportedSessionId ?? agent.SessionId) is not { } session)
        {
            return Unit.Value;
        }

        // why: the agent is looked at before its conversation, so a turn that begins in between shows in the conversation
        var idle = await Untouched(agent, typed, cancellationToken).ConfigureAwait(false);
        var read = await conversations.Read(session.Value, after: null, Lines, cancellationToken).ConfigureAwait(false);
        return read is not null && Fate(read.Lines, wake.Payload, since, idle) is { } arrived
            ? await Resolve(wake, arrived, cancellationToken).ConfigureAwait(false)
            : Unit.Value;
    }

    // True: it is there. False: it is certain not to be. Null: nobody can tell.
    private static bool? Fate(IReadOnlyList<MateLine> lines, string sent, DateTimeOffset since, bool idle)
    {
        var said = lines.Where(l => l.At >= since).ToList();
        if (said.Exists(l => l.Yours && Is(l.Text, sent)))
        {
            return true;
        }

        // why: anything said since may be the message in another form, so only silence proves that it is missing. A slash command can run without a line of its own
        return idle && said.Count == 0 && !sent.StartsWith('/') ? false : null;
    }

    // Whether nothing can still bring the message into the conversation: the session is gone, or the agent stands at an empty box with no turn begun since.
    private async ValueTask<bool> Untouched(LaunchRow agent, CardWakeTyped? typed, CancellationToken cancellationToken)
    {
        if (!turns.Settled(typed?.At ?? turns.Since))
        {
            return false;
        }

        if (await targets.Gone(agent, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        return typed is not null && (ports.Files.TurnEndedAt(agent.Id) ?? ports.Files.TurnFailedAt(agent.Id)) == typed.Turn
            && await ports.Terminal.HasEmptyBox(agent.Id, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> Resolve(CardWake wake, bool arrived, CancellationToken cancellationToken)
    {
        var resolved = await ports.Wakes.Resolve(wake.Request, arrived, cancellationToken).ConfigureAwait(false);
        if (resolved.IsSuccess)
        {
            turns.Known(wake.Request);
        }

        return resolved;
    }

    // why: the agent can wrap a pasted text in a tag, and its lines can break elsewhere
    private static bool Is(string said, string sent)
    {
        var (line, text) = (Squeeze(said), Squeeze(sent));
        return string.Equals(line, text, StringComparison.Ordinal)
            || (text.Length >= Telling && line.Contains(text[..Math.Min(Compared, text.Length)], StringComparison.Ordinal));
    }

    private static string Squeeze(string text) => new([.. text.Where(static c => !char.IsWhiteSpace(c) && !char.IsControl(c))]);
}
