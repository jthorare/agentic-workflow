namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>The last turn end at which a skill's session needed its owner, folded from 'launch.owner-waiting' (issue 4966). It says what was asked and when, not that the session still waits: whether a turn runs now is in <c>ILaunchFiles</c>.</summary>
/// <param name="Reason">'question', 'noResult', 'unreadable' or 'skillUpdated'.</param>
/// <param name="Text">The skill's question, or null for every other reason.</param>
/// <param name="At">When it was recorded.</param>
/// <param name="Sequence">The event's ledger sequence: one per turn end, so a later ask has a higher one.</param>
public sealed record LaunchOwnerWait(string Reason, string? Text, DateTimeOffset At, long Sequence);
