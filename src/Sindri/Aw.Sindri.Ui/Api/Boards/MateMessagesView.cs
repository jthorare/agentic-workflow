namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>What GET /sindri/mate/messages answers: a part of the owner's conversation with the Mate, oldest first.</summary>
/// <param name="Conversation">Names the conversation; another name means that the Mate started a new one. Null when there is no chat.</param>
/// <param name="State">'idle', 'working', 'asking' or 'unknown'.</param>
/// <param name="Messages">The messages.</param>
/// <param name="Earlier">Messages before the first one here are left out.</param>
/// <param name="More">Newer messages follow: ask again.</param>
internal sealed record MateMessagesView(string? Conversation, string State, IReadOnlyList<MateMessageView> Messages, bool Earlier = false, bool More = false);
