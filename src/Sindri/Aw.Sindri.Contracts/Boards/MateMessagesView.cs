namespace Aw.Sindri.Contracts.Boards;

/// <summary>What GET /sindri/mate/messages answers: a part of the owner's conversation with the Mate, oldest first.</summary>
/// <param name="Conversation">Names the conversation; another name means that the Mate started again. Null when there is no chat.</param>
/// <param name="State">'idle', 'working', 'asking' or 'unknown'.</param>
/// <param name="Messages">The messages.</param>
/// <param name="Earlier">Messages before the first one here are left out.</param>
/// <param name="More">Newer messages follow: ask again.</param>
/// <param name="Before">The place to ask older messages before; only on an answer of older messages that has more before it.</param>
/// <param name="Continues">Still the transcript of the asked conversation, also after a restart that resumed it: the messages follow the asked place.</param>
public sealed record MateMessagesView(
    string? Conversation,
    string State,
    IReadOnlyList<MateMessageView> Messages,
    bool Earlier = false,
    bool More = false,
    bool Continues = false,
    long? Before = null);
