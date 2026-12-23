namespace Aw.Sindri.Core.Launches;

/// <summary>The last turn end at which a skill's session needed its owner, folded from 'launch.owner-waiting' (issue 4966). It says what was asked and when, not that the session still waits: whether a turn runs now is in <see cref="ILaunchFiles"/>.</summary>
/// <param name="Reason">'question', 'noResult', 'unreadable' or 'skillUpdated'.</param>
/// <param name="Text">The skill's question, or null for every other reason.</param>
/// <param name="At">When it was recorded.</param>
/// <param name="Sequence">The event's ledger sequence: one per turn end, so a later ask has a higher one.</param>
public sealed record LaunchOwnerWait(string Reason, string? Text, DateTimeOffset At, long Sequence)
{
    /// <summary>
    /// Whether a prompt reached the agent after this was recorded: the owner answered, or something else started a turn, so what was asked then is not asked now
    /// (GH-5917). An answer still in the agent's input box is no prompt. The engine records a new wait if the agent stops again without a result.
    /// </summary>
    /// <param name="prompted">When the session's last prompt was, from <see cref="ILaunchFiles.PromptedAt"/>.</param>
    /// <returns>True when the prompt is the later one.</returns>
    public bool PromptedPast(DateTimeOffset? prompted) => prompted > At;
}
