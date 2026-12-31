namespace Aw.Sindri.Contracts.Boards;

/// <summary>The body of POST /sindri/mate/messages.</summary>
/// <param name="Id">A lower-case UUID version 7. The same text is sent again under the same id, so Sindri types it once.</param>
/// <param name="Text">One line, at most 4000 characters.</param>
/// <param name="Conversation">The conversation it was written for.</param>
public sealed record MateMessageBody(string Id, string Text, string Conversation);
