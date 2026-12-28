namespace Aw.Transcripts.Core.Ports;

/// <summary>The newest thing one agent session said, read from the end of its file so a long session costs no more than a short one.</summary>
public interface ILastAgentReply
{
    /// <summary>The last message of the session with this id: what the agent wrote after its last tool use, or before it when it wrote nothing after.</summary>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="provider">The agent that wrote it; null when the caller doesn't know, then the id alone decides.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The reply; null when no file is found or it can't be read.</returns>
    public ValueTask<AgentReply?> Of(string agentSession, TranscriptProvider? provider, CancellationToken cancellationToken);
}
