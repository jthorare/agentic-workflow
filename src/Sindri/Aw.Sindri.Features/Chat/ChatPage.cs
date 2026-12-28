using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Chat;

/// <summary>One part of a conversation as a chat reads it (issues 5668, 6039, 6936): the newest lines, those after a place, or older ones.</summary>
internal static class ChatPage
{
    internal const int Most = 50;
    private const int MaxCharacters = 20_000;

    /// <summary>Refuses a 'before' that has no conversation or comes with an 'after'.</summary>
    /// <param name="after">The place to read after.</param>
    /// <param name="conversation">The conversation the places belong to.</param>
    /// <param name="before">The place to read before.</param>
    /// <returns>The refusal, or null.</returns>
    internal static Error? Shape(long? after, string? conversation, long? before) =>
        before is not null && (after is not null || conversation is null) ? SindriErrors.InvalidInput.With("'before' needs 'conversation' and comes without 'after'") : null;

    /// <summary>The messages of a part, without the lines a chat doesn't show.</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="other">The name of the side that isn't the owner.</param>
    /// <returns>The messages.</returns>
    internal static List<ChatMessage> Messages(IEnumerable<MateLine> lines, string other) => [.. lines.Select(line => Message(line, other))];

    /// <summary>What a caller sends as 'before' next.</summary>
    /// <param name="part">The part read.</param>
    /// <param name="shown">How many messages of it are shown.</param>
    /// <returns>The place; without a message the caller has no seq to go on from (issue 6936).</returns>
    internal static long? Before(MateTranscript part, int shown) => part.Before ?? (part is { Earlier: true, Lines: [var first, ..] } && shown == 0 ? first.Seq : null);

    /// <summary>The word for what a session is doing.</summary>
    /// <param name="state">The state.</param>
    /// <returns>'working', 'asking', 'idle' or 'unknown'.</returns>
    internal static string Doing(SessionState state) => state switch
    {
        SessionState.Running => "working",
        SessionState.Asking => "asking",
        SessionState.Idle => "idle",
        SessionState.Unknown => "unknown",
        _ => "unknown",
    };

    // why: a question stands at the end, so a longer text loses its start
    private static ChatMessage Message(MateLine line, string other)
    {
        var from = Math.Max(0, line.Text.Length - MaxCharacters);
        if (from > 0 && char.IsLowSurrogate(line.Text[from]))
        {
            from++;
        }

        return new ChatMessage(line.Seq, line.Yours ? "you" : other, line.At, line.Text[from..], Cut: from > 0);
    }
}
