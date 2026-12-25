using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>A session that ended in the last ten minutes (collector spec CA-1).</summary>
/// <param name="Session">The session as last seen.</param>
/// <param name="EndedAt">When the collector noticed it was gone.</param>
/// <param name="Resume">The argv that resumes it (human callers only; null when the agent has no resume form or the id is unknown).</param>
public sealed record EndedSessionRow(SessionRow Session, DateTimeOffset EndedAt, IReadOnlyList<string>? Resume)
{
    /// <summary>The folder the session ran in, or null when it is not known or the caller is a paired device (the path is this computer's). An agent that finds a session by its folder resumes only from there (issue 6565).</summary>
    public string? Cwd { get; init; }
}
