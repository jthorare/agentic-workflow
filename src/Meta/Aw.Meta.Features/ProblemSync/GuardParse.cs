namespace Aw.Meta.Features.ProblemSync;

/// <summary>The outcome of reading a state file: the snapshot, or why the file cannot be used.</summary>
/// <param name="Snapshot">What the file says; null when it cannot be used.</param>
/// <param name="Problem">Why it cannot be used; null when it can.</param>
internal sealed record GuardParse(GuardSnapshot? Snapshot, string? Problem);
