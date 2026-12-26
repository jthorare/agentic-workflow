using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Sessions;

/// <summary>Transcript files, only ever stat'ed (collector spec §5.2, §5.3): a modification time, or that there is none, is all anyone learns of one.</summary>
public interface ITranscripts
{
    /// <summary>When the session's transcript last changed.</summary>
    /// <param name="agent">The agent (its catalog 'transcripts' glob).</param>
    /// <param name="session">The session id, when known.</param>
    /// <param name="hinted">A path the state file or an open file link gave, or null.</param>
    /// <returns>The modification time, or null when there is no transcript.</returns>
    public DateTimeOffset? LastWrite(AgentEntry agent, SessionId? session, string? hinted);

    /// <summary>Whether the session is known to have no transcript: every place one would be was read, and none holds it.</summary>
    /// <param name="agent">The agent (its catalog 'transcripts' glob).</param>
    /// <param name="session">The session id.</param>
    /// <returns>False when there is one, or when it can't be told.</returns>
    public bool Missing(AgentEntry agent, SessionId session) => false;
}
