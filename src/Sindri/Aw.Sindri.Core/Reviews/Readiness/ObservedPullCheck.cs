namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>One check run or status on the pinned head.</summary>
/// <param name="Name">The check's name.</param>
/// <param name="IsStatus">Whether it is a commit status.</param>
/// <param name="AppId">The App that reported a check run; null for a status.</param>
/// <param name="Conclusion">success, failure, neutral, skipped, cancelled, timed_out, action_required or pending.</param>
public sealed record ObservedPullCheck(string Name, bool IsStatus, long? AppId, string Conclusion);
