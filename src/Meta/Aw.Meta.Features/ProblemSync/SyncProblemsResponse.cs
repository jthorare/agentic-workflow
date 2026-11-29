namespace Aw.Meta.Features.ProblemSync;

/// <summary>The SyncProblems response: how many events of each kind the call appended.</summary>
/// <param name="Opened">problem.opened events.</param>
/// <param name="Changed">problem.changed events.</param>
/// <param name="Escalated">problem.escalated events.</param>
/// <param name="Resolved">problem.resolved events.</param>
/// <param name="Overridden">problem.overridden events.</param>
/// <param name="Warning">Why nothing was written when the state file could not be used; null otherwise.</param>
public sealed record SyncProblemsResponse(int Opened, int Changed, int Escalated, int Resolved, int Overridden, string? Warning = null);
