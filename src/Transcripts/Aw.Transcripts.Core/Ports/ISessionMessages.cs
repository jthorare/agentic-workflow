using Aw.Transcripts.Core.Messages;

namespace Aw.Transcripts.Core.Ports;

/// <summary>Follows what one running agent session and its human say to each other, cheap enough to ask every second.</summary>
public interface ISessionMessages
{
    /// <summary>The messages after a position, or the newest ones.</summary>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="after">The <see cref="SessionMessage.Seq"/> of the last message the caller has; null for the newest messages.</param>
    /// <param name="most">The most messages to answer.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages; null when no Claude Code, Codex or Antigravity transcript of that session can be read.</returns>
    public ValueTask<SessionMessages?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken);

    /// <summary>The newest messages before a place, read backwards from it in a bounded window.</summary>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="before">A <see cref="SessionMessage.Seq"/> or <see cref="SessionMessages.Before"/> from an earlier answer.</param>
    /// <param name="most">The most messages to answer.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The messages; null when no transcript of that session can be read or the place is not one in it.</returns>
    public ValueTask<SessionMessages?> ReadBefore(string agentSession, long before, int most, CancellationToken cancellationToken);
}
