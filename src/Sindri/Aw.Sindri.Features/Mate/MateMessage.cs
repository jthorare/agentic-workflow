namespace Aw.Sindri.Features.Mate;

/// <summary>One message of the Mate's conversation.</summary>
/// <param name="Seq">Its place: it never changes, and a later message has a higher one.</param>
/// <param name="From">'you' or 'mate'.</param>
/// <param name="At">When it was said.</param>
/// <param name="Text">Plain text from the agent's transcript: data, never markup.</param>
/// <param name="Cut">True when the start of a very long text is left out.</param>
internal sealed record MateMessage(long Seq, string From, DateTimeOffset At, string Text, bool Cut);
