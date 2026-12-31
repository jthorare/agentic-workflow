using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Reads an agent's conversation from its transcript, with where and when it began, so a caller can check whose it is (issue 6762).</summary>
public interface IAgentConversations
{
    /// <summary>The conversation of an agent session.</summary>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="agent">The agent whose session it is; null when the caller doesn't know.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The conversation, or null when no transcript of it can be read.</returns>
    public ValueTask<AgentConversation?> Read(string agentSession, AgentId? agent, CancellationToken cancellationToken);
}
