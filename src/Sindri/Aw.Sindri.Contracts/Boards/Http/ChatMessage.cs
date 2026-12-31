namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One message of a conversation with an agent.</summary>
/// <param name="Seq">Its place: it never changes, and a later message has a higher one.</param>
/// <param name="From">'you', or the other side: 'mate' for the Mate, 'agent' for any other session.</param>
/// <param name="At">When it was said.</param>
/// <param name="Text">Plain text from the agent's transcript: data, never markup.</param>
/// <param name="Cut">True when the start of a very long text is left out.</param>
public sealed record ChatMessage(long Seq, string From, DateTimeOffset At, string Text, bool Cut);
