namespace Aw.Sindri.Contracts.Boards;

/// <summary>One message of the conversation with the Mate.</summary>
/// <param name="Seq">Its place in this conversation.</param>
/// <param name="From">'you' or 'mate'.</param>
/// <param name="At">When it was said.</param>
/// <param name="Text">Plain text: data, never markup.</param>
/// <param name="Cut">The start of a very long text is left out.</param>
public sealed record MateMessageView(long Seq, string From, DateTimeOffset At, string Text, bool Cut = false);
