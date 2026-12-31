using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Transcripts.Core;
using Aw.Transcripts.Core.Ports;

namespace Aw.Sindri.Host.Models;

/// <summary>An agent's last message from the local transcripts. It only reads.</summary>
/// <param name="replies">The last message of a session.</param>
internal sealed class CorpusAgentLastMessage(ILastAgentReply replies) : IAgentLastMessage, IAgentConversations
{
    /// <inheritdoc />
    public async ValueTask<string?> Of(string agentSession, CancellationToken cancellationToken) =>
        (await Read(agentSession, agent: null, cancellationToken).ConfigureAwait(false))?.Text;

    /// <inheritdoc />
    public async ValueTask<AgentConversation?> Read(string agentSession, AgentId? agent, CancellationToken cancellationToken) =>
        await replies.Of(agentSession, Provider(agent), cancellationToken).ConfigureAwait(false) is { } reply ? new AgentConversation(End(reply.Text), reply.Folder, reply.BeganAt) : null;

    // An agent that the owner added to the catalog has a name of its own, which says nothing about whose transcripts it writes.
    private static TranscriptProvider? Provider(AgentId? agent) => TranscriptProviderNames.TryParse(agent?.Value, out var provider) ? provider : null;

    // why: the question is at the end, so a longer message loses its start
    private static string? End(string? text) => text is { Length: > IAgentLastMessage.MaxCharacters } ? "..." + text[^IAgentLastMessage.MaxCharacters..] : text;
}
