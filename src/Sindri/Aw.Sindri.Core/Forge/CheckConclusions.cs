namespace Aw.Sindri.Core.Forge;

/// <summary>
/// The one rule for what a check run's conclusion says (#6883), shared by the board, the review page and the workflow blocks. A cancelled check ran nothing to the end (no free runner, a superseded run),
/// so it is neither a failure nor a pass. A job that ran past its time limit is a failure: the forge adapter reads it as timed_out, not as cancelled.
/// </summary>
public static class CheckConclusions
{
    private const string CancelledWord = "cancelled";

    /// <summary>Whether the check was cancelled.</summary>
    /// <param name="conclusion">The forge's conclusion.</param>
    /// <returns>True for cancelled.</returns>
    public static bool IsCancelled(string conclusion) => string.Equals(conclusion, CancelledWord, StringComparison.Ordinal);

    /// <summary>Whether the check ran and went wrong. A word this build doesn't know counts as wrong, so it is never read as a pass.</summary>
    /// <param name="conclusion">The forge's conclusion; "pending" or empty while it has none.</param>
    /// <returns>True for a failure.</returns>
    public static bool IsFailed(string conclusion) => conclusion is not ("success" or "neutral" or "skipped" or "pending" or "" or CancelledWord);

    /// <summary>Whether the check ran and did not go wrong.</summary>
    /// <param name="conclusion">The forge's conclusion.</param>
    /// <returns>True for success, neutral and skipped.</returns>
    public static bool IsPassed(string conclusion) => !IsFailed(conclusion) && !IsUnfinished(conclusion) && !IsCancelled(conclusion);

    /// <summary>Whether the check has no conclusion yet.</summary>
    /// <param name="conclusion">The forge's conclusion.</param>
    /// <returns>True for pending and for none.</returns>
    public static bool IsUnfinished(string conclusion)
    {
        ArgumentNullException.ThrowIfNull(conclusion);
        return conclusion.Length == 0 || string.Equals(conclusion, "pending", StringComparison.Ordinal);
    }

    /// <summary>Whether the runs hold a cancelled check and no failed one.</summary>
    /// <param name="runs">The runs on one head.</param>
    /// <returns>True when cancelling is the only trouble.</returns>
    public static bool OnlyCancelled(IReadOnlyList<PullCheckRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        return runs.Any(static r => IsCancelled(r.Conclusion)) && !runs.Any(static r => IsFailed(r.Conclusion));
    }
}
