namespace Aw.Sindri.Core.FixProofs;

/// <summary>How often a card was checked before the verdict it shows. It counts over every check and commit the card ever had.</summary>
/// <param name="Times">How often the check was started.</param>
/// <param name="Others">How often the verdict was another one than the newest.</param>
/// <param name="OthersHere">How many of those were on the newest proof's two commits.</param>
/// <param name="WithoutVerdict">How many starts have no verdict: stopped, failed or still running.</param>
public sealed record ProofTally(int Times, int Others, int OthersHere, int WithoutVerdict)
{
    /// <summary>Counts a card's history.</summary>
    /// <param name="history">The history.</param>
    /// <returns>The counts.</returns>
    public static ProofTally Of(ProofHistory history)
    {
        ArgumentNullException.ThrowIfNull(history);
        var newest = history.Newest;
        var others = history.Proofs.Where(p => p.Verdict != newest?.Verdict).ToList();
        var times = Math.Max(history.Starts, history.Proofs.Count);
        return new ProofTally(times, others.Count, others.Count(p => Same(p.OldCommit, newest?.OldCommit) && Same(p.NewCommit, newest?.NewCommit)),
            Math.Max(0, times - history.Proofs.Count - history.Reused));
    }

    private static bool Same(string commit, string? other) => string.Equals(commit, other, StringComparison.Ordinal);
}
