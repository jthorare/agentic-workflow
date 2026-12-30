using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>What Sindri found when it ran a card's check on two commits. It belongs to that check and to the new commit, and is never changed.</summary>
/// <param name="Card">The card.</param>
/// <param name="CheckHash">The hash of the check that ran.</param>
/// <param name="OldCommit">The commit before the repair.</param>
/// <param name="NewCommit">The commit with the repair.</param>
/// <param name="At">When Sindri looked up the two commits, before the first run.</param>
/// <param name="Verdict">The verdict.</param>
/// <param name="Reason">What it rests on.</param>
/// <param name="Runs">Every run, the old commit first.</param>
/// <param name="Pictures">The commits a picture was kept of.</param>
public sealed record FixProof(BoardCardId Card, string CheckHash, string OldCommit, string NewCommit, DateTimeOffset At, ProofVerdict Verdict, string Reason, IReadOnlyList<ProofRun> Runs, IReadOnlyList<ProofSide> Pictures)
{
    /// <summary>The check that ran, in plain words: a line per step with what it expects.</summary>
    public IReadOnlyList<string> Steps { get; init; } = [];

    /// <summary>Who named the old commit by hand, or null when Sindri took the one the repair branched from.</summary>
    public string? OldNamedBy { get; init; }

    /// <summary>Whether the proof still speaks for the card.</summary>
    /// <param name="checkHash">The hash of the card's check now, or null when it has none.</param>
    /// <param name="head">The card's commit now, or null when it can't be read.</param>
    /// <returns>Why not, or <see cref="ProofAge.Current"/>.</returns>
    public ProofAge AgeAt(string? checkHash, string? head) =>
        !string.Equals(checkHash, CheckHash, StringComparison.Ordinal) ? ProofAge.CheckChanged
        : head is null ? ProofAge.CommitUnknown
        : string.Equals(head, NewCommit, StringComparison.Ordinal) ? ProofAge.Current
        : ProofAge.CommitChanged;
}
