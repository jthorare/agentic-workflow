using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Contracts.Sessions;

/// <summary>What GET /sindri/sessions/{provider}/{id}/messages answers: the Mate's chat's shape, and whether a message can be typed into the session.</summary>
/// <param name="Conversation">Names the conversation. Null when there is no chat.</param>
/// <param name="State">'idle', 'working', 'asking', 'unknown' or 'ended'.</param>
/// <param name="Messages">The messages, oldest first.</param>
/// <param name="Earlier">Messages before the first one here are left out.</param>
/// <param name="More">Newer messages follow: ask again.</param>
/// <param name="Continues">Still the transcript of the asked conversation.</param>
/// <param name="CanSend">False for a session that Sindri can't type into.</param>
/// <param name="Before">The place to ask older messages before.</param>
public sealed record SessionMessagesView(
    string? Conversation, string State, IReadOnlyList<MateMessageView> Messages, bool Earlier = false, bool More = false, bool Continues = false, bool CanSend = false, long? Before = null);
