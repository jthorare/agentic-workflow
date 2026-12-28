using System.Text.Json.Serialization;
using Aw.Sindri.Features.Chat;

namespace Aw.Sindri.Features.SessionChat;

/// <summary>A part of a session's conversation, oldest message first: the Mate's chat's shape and whether the owner can write back.</summary>
/// <param name="Conversation">Names the conversation. Null when there is no chat: the agent has none, or its transcript isn't there yet.</param>
/// <param name="State">'idle', 'working', 'asking' (it waits for an answer in its terminal), 'unknown' or 'ended'.</param>
/// <param name="Messages">The messages.</param>
/// <param name="Earlier">True when messages before the first one here (and after the asked place) are left out.</param>
/// <param name="More">True when newer messages follow: ask again with the last one's place.</param>
/// <param name="Continues">True when this is still the transcript of the asked conversation: the messages follow the asked place.</param>
/// <param name="CanSend">True when Sindri can type into the session: it runs on Sindri's own tmux server and hasn't ended.</param>
internal sealed record GetSessionMessagesResponse(string? Conversation, string State, IReadOnlyList<ChatMessage> Messages, bool Earlier, bool More, bool Continues, bool CanSend)
{
    /// <summary>What to send as 'before' next: on an answer that has <see cref="Earlier"/> true, when 'before' was asked or no message is here. Left out otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Before { get; init; }
}
