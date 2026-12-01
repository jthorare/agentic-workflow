namespace Aw.Meta.Features.ProblemSync;

/// <summary>The SyncProblems request: turn one session's retry guard state into events.</summary>
/// <param name="Session">The session id.</param>
public sealed record SyncProblemsRequest(string Session);
