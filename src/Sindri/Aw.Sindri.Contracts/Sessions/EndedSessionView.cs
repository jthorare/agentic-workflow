namespace Aw.Sindri.Contracts.Sessions;

/// <summary>A session that ended recently, with the command that resumes it.</summary>
/// <param name="Session">Session: the row as it last was.</param>
/// <param name="EndedAt">EndedAt, as served.</param>
/// <param name="Resume">Resume: the argv, or null when none is known (or hidden from a session caller).</param>
/// <param name="Cwd">Cwd: the folder the session ran in; null from a server that doesn't serve it, or when it is not known.</param>
public sealed record EndedSessionView(SessionRowView Session, DateTimeOffset EndedAt, IReadOnlyList<string>? Resume, string? Cwd = null);
