using System.Text.Json.Serialization;
using Aw.Sindri.Features.Chat;

namespace Aw.Sindri.Features.Mate;

/// <summary>A part of the Mate's conversation, oldest message first.</summary>
/// <param name="Conversation">Names the conversation; another name means that the Mate started again. Null when there is no chat: the Mate isn't running, isn't seen yet, or its agent has none.</param>
/// <param name="State">'idle', 'working', 'asking' (it waits for an answer in its terminal) or 'unknown'.</param>
/// <param name="Messages">The messages.</param>
/// <param name="Earlier">True when messages before the first one here (and after the asked place) are left out.</param>
/// <param name="More">True when newer messages follow: ask again with the last one's place.</param>
/// <param name="Continues">True when this is still the transcript of the asked conversation, also after a restart that resumed it: the messages follow the asked place.</param>
internal sealed record GetMateMessagesResponse(string? Conversation, string State, IReadOnlyList<ChatMessage> Messages, bool Earlier, bool More, bool Continues)
{
    /// <summary>What to send as 'before' next: on an answer that has <see cref="Earlier"/> true, when 'before' was asked or no message is here. Left out otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Before { get; init; }
}
