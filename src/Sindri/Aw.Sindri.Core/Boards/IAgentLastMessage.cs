namespace Aw.Sindri.Core.Boards;

/// <summary>The last thing an agent said, from its transcript (issue 5811): a card shows the whole question, which the pane can't.</summary>
public interface IAgentLastMessage
{
    /// <summary>The last assistant message of the session, scrubbed; untrusted text.</summary>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The message, or null when no transcript has one.</returns>
    public ValueTask<string?> Of(string agentSession, CancellationToken cancellationToken);
}
