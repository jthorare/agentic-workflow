namespace Aw.Transcripts.Core.Messages;

/// <summary>A part of a session's messages, oldest first.</summary>
/// <param name="Messages">The messages.</param>
/// <param name="Earlier">True when messages between the asked position (or the start) and the first one here are left out.</param>
/// <param name="More">True when newer messages follow the last one here: ask again with its position.</param>
public sealed record SessionMessages(IReadOnlyList<SessionMessage> Messages, bool Earlier, bool More)
{
    /// <summary>The place to ask older messages before; only on an answer of older messages that has more before it.</summary>
    public long? Before { get; init; }
}
