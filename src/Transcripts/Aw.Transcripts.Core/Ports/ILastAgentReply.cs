namespace Aw.Transcripts.Core.Ports;

/// <summary>The newest thing one agent session said, read from the end of its file so a long session costs no more than a short one.</summary>
public interface ILastAgentReply
{
    /// <summary>The last agent turn of the session whose file name ends with the id.</summary>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The scrubbed text; null when no file or no agent turn is found.</returns>
    public ValueTask<string?> Of(string agentSession, CancellationToken cancellationToken);
}
