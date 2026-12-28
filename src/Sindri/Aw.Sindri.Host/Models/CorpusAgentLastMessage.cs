using Aw.Sindri.Core.Boards;
using Aw.Transcripts.Core.Ports;

namespace Aw.Sindri.Host.Models;

/// <summary>An agent's last message from the local transcripts. It only reads.</summary>
/// <param name="replies">The last message of a session.</param>
internal sealed class CorpusAgentLastMessage(ILastAgentReply replies) : IAgentLastMessage, IAgentConversations
{
    /// <inheritdoc />
    public async ValueTask<string?> Of(string agentSession, CancellationToken cancellationToken) =>
        (await Read(agentSession, cancellationToken).ConfigureAwait(false))?.Text;

    /// <inheritdoc />
    public async ValueTask<AgentConversation?> Read(string agentSession, CancellationToken cancellationToken) =>
        await replies.Of(agentSession, cancellationToken).ConfigureAwait(false) is { } reply ? new AgentConversation(End(reply.Text), reply.Folder, reply.BeganAt) : null;

    // why: the question is at the end, so a longer message loses its start
    private static string? End(string? text) => text is { Length: > IAgentLastMessage.MaxCharacters } ? "..." + text[^IAgentLastMessage.MaxCharacters..] : text;
}
