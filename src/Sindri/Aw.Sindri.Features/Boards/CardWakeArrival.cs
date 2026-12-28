using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Looks for the uncertain messages in their agents' own conversations (issue 7124). One that is there was delivered. One that is certain not to be there may
/// go out at most once more. Any other stays uncertain, and a person looks.
/// </summary>
/// <param name="ports">The queue, the turns the hooks reported and the terminal.</param>
/// <param name="targets">The launches.</param>
/// <param name="turns">What this process knows about each message it typed.</param>
/// <param name="transcript">The conversations; without them nothing is decided.</param>
internal sealed class CardWakeArrival(CardWakePorts ports, CardReplyTargets targets, CardWakeTurns turns, IMateTranscript? transcript = null)
{
    private const int Lines = 200;

    // why: a short text such as "ok" is also a part of other messages, so only a longer one may stand inside a line
    private const int Telling = 20;
    private const int Compared = 200;

    /// <summary>Decides what can be decided now.</summary>
    /// <param name="cancellationToken">Cancels the reads and the writes.</param>
    /// <returns>The messages that are certain not to have arrived and may go out once more, and the first error.</returns>
    internal async ValueTask<(IReadOnlyList<CardWake> Missing, Result<Unit> Done)> Pass(CancellationToken cancellationToken)
    {
        if (transcript is null)
        {
            return ([], Unit.Value);
        }

        var uncertain = await ports.Wakes.Uncertain(cancellationToken).ConfigureAwait(false);
        if (uncertain.IsError)
        {
            return ([], uncertain.Error);
        }

        var missing = new List<CardWake>();
        var first = Results.Success(Unit.Value);
        foreach (var wake in uncertain.Value.Where(w => turns.MayLook(w.Request)))
        {
            var lost = await Missing(transcript, wake, cancellationToken).ConfigureAwait(false);
            first = first.IsError || lost.IsSuccess ? first : lost.Error;
            if (lost is { IsSuccess: true, Value: true })
            {
                missing.Add(wake);
            }
        }

        return (missing, first);
    }

    private async ValueTask<Result<bool>> Missing(IMateTranscript conversations, CardWake wake, CancellationToken cancellationToken)
    {
        if (wake.Launch is not { } name)
        {
            return false;
        }

        var launch = LaunchId.From(name);
        var session = await Session(launch, cancellationToken).ConfigureAwait(false);
        if (session.IsError)
        {
            return session.Error;
        }

        // why: the agent is looked at before its conversation, so a turn that begins in between shows in the conversation
        var untouched = await Untouched(wake, launch, cancellationToken).ConfigureAwait(false);
        var read = session.Value is { } conversation ? await conversations.Read(conversation, after: null, Lines, cancellationToken).ConfigureAwait(false) : null;
        return read is null ? false : await Judged(wake, read.Lines, untouched, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<bool>> Judged(CardWake wake, IReadOnlyList<MateLine> lines, bool untouched, CancellationToken cancellationToken)
    {
        if ((turns.Typed(wake.Request)?.At ?? wake.At) is not { } since)
        {
            return false;
        }

        var said = lines.Where(l => l.At >= since).ToList();
        return said.Exists(l => l.Yours && Is(l.Text, wake.Payload))
            ? await Arrived(wake, cancellationToken).ConfigureAwait(false)
            : Weighed(wake, silent: untouched && said.Count == 0);
    }

    private async ValueTask<Result<string?>> Session(LaunchId launch, CancellationToken cancellationToken)
    {
        var row = await targets.Row(launch, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : Results.Success((row.Value?.ReportedSessionId ?? row.Value?.SessionId)?.Value);
    }

    // why: anything said since may be the message in another form, so only silence proves that it is missing
    private bool Weighed(CardWake wake, bool silent)
    {
        var removed = silent && turns.Typed(wake.Request) is { Stood: true };
        turns.Note(wake.Request, t => t with { Removed = removed });
        return silent && !removed && MayRepeat(wake);
    }

    private bool MayRepeat(CardWake wake) =>
        turns.Typed(wake.Request) is { Twice: false } typed && turns.MayRepeat(typed) && IsPlain(wake.Payload) && !CardColumnLines.Is(wake);

    // why: only plain text goes out again, and plain text begins with a letter or a digit
    private static bool IsPlain(string text) => text.TrimStart() is { Length: > 0 } words && char.IsLetterOrDigit(words[0]);

    // Whether the agent stands at an empty box with no turn begun since the message was typed.
    private async ValueTask<bool> Untouched(CardWake wake, LaunchId launch, CancellationToken cancellationToken)
    {
        if (turns.Typed(wake.Request) is not { } typed)
        {
            return false;
        }

        if (await ports.Terminal.Holds(launch, wake.Payload, cancellationToken).ConfigureAwait(false))
        {
            turns.Note(wake.Request, static t => t with { Stood = true });
            return false;
        }

        return (ports.Files.TurnEndedAt(launch) ?? ports.Files.TurnFailedAt(launch)) == typed.Turn
            && await ports.Terminal.HasEmptyBox(launch, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<bool>> Arrived(CardWake wake, CancellationToken cancellationToken)
    {
        var settled = await ports.Wakes.Arrived(wake.Request, cancellationToken).ConfigureAwait(false);
        if (settled.IsError)
        {
            return settled.Error;
        }

        turns.Known(wake.Request);
        return false;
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
