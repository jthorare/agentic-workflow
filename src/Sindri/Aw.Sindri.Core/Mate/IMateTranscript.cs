namespace Aw.Sindri.Core.Mate;

/// <summary>Reads what the Mate's agent session and its human said, from the agent's own transcript.</summary>
public interface IMateTranscript
{
    /// <summary>The lines after a place, or the newest ones.</summary>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="after">The <see cref="MateLine.Seq"/> of the last line the caller has; null for the newest lines.</param>
    /// <param name="most">The most lines to answer.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The lines, or null when the session has no transcript that can be read.</returns>
    public ValueTask<MateTranscript?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken);

    /// <summary>The newest lines before a place.</summary>
    /// <param name="agentSession">The agent's own session id.</param>
    /// <param name="before">A <see cref="MateLine.Seq"/> or <see cref="MateTranscript.Before"/> from an earlier answer.</param>
    /// <param name="most">The most lines to answer.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The lines, or null when no transcript can be read or the place is not one in it.</returns>
    public ValueTask<MateTranscript?> ReadBefore(string agentSession, long before, int most, CancellationToken cancellationToken);
}
