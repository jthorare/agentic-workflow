using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Testing;

/// <summary>Transcript modification times in memory, by session id.</summary>
public sealed class FakeTranscripts : ITranscripts
{
    private readonly Dictionary<string, DateTimeOffset> _writes = new(StringComparer.Ordinal);

    /// <summary>Sets the modification time of a session's transcript.</summary>
    /// <param name="session">The session id.</param>
    /// <param name="at">The time.</param>
    /// <returns>These transcripts.</returns>
    public FakeTranscripts With(string session, DateTimeOffset at)
    {
        _writes[session] = at;
        _ = _missing.Remove(session);
        return this;
    }

    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);

    /// <summary>Says that a session has no transcript.</summary>
    /// <param name="session">The session id.</param>
    /// <returns>These transcripts.</returns>
    public FakeTranscripts Without(string session)
    {
        _ = _missing.Add(session);
        return this;
    }

    /// <inheritdoc/>
    public bool Missing(AgentEntry agent, SessionId session) => _missing.Contains(session.Value);

    /// <inheritdoc/>
    public DateTimeOffset? LastWrite(AgentEntry agent, SessionId? session, string? hinted) =>
        session is { } id && _writes.TryGetValue(id.Value, out var at) ? at : null;
}
