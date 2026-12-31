using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>The latest proof for one card, shared by the board projection and the numbers fold.</summary>
public sealed record BoardCardProofSummary(
    ProofVerdict Verdict, ProofKind Kind, string HeadCommit, string Digest, string Provenance, bool HasPictures,
    DateTimeOffset RecordedAt, ProofOutcome? PrimaryOutcome, int OutcomeCount, int ObjectiveCount, bool NeedsSubjectiveSignoff,
    string? SubjectiveApprovedBy, bool TerminalProven = false, string? MergedAtCommit = null)
{
    internal static BoardCardProofSummary From(BoardCardProofRecorded p, DateTimeOffset at) =>
        new(p.Verdict, p.Kind, p.HeadCommit, p.Digest, p.Provenance, p.HasPictures, at, p.PrimaryOutcome,
            p.OutcomeCount, p.ObjectiveCount, p.NeedsSubjectiveSignoff, p.SubjectiveApprovedBy);

    /// <summary>Whether the board still reports this proof's head, evidence and verdict.</summary>
    /// <param name="proof">The proof to compare.</param>
    /// <returns>Whether the summary agrees.</returns>
    public bool Matches(FixProof proof)
    {
        ArgumentNullException.ThrowIfNull(proof);
        return Kind == proof.Kind && Verdict == proof.Verdict
            && string.Equals(HeadCommit, proof.NewCommit, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Digest, proof.Digest(), StringComparison.Ordinal);
    }

    internal BoardCardProofSummary Merged(string? head) =>
        Verdict == ProofVerdict.Fixed && !string.IsNullOrWhiteSpace(head) && string.Equals(HeadCommit, head, StringComparison.OrdinalIgnoreCase)
            ? this with { TerminalProven = true, MergedAtCommit = head }
            : this;

    /// <summary>Releases the merge lock when the card reopens.</summary>
    /// <returns>The summary without a merge lock.</returns>
    public BoardCardProofSummary Reopened() => this with { TerminalProven = false, MergedAtCommit = null };

    /// <summary>Releases the previous pull request's lock when the card changes its primary pull request.</summary>
    /// <param name="before">Previous pull request.</param>
    /// <param name="after">New pull request.</param>
    /// <returns>The summary for the new binding.</returns>
    public BoardCardProofSummary Rebound(string? before, string? after) =>
        string.Equals(before, after, StringComparison.OrdinalIgnoreCase) ? this : Reopened();

    /// <summary>Updates the lock when the card enters or leaves its board's completion column.</summary>
    /// <param name="from">Previous column.</param>
    /// <param name="to">New column.</param>
    /// <param name="done">Completion column.</param>
    /// <param name="hasPr">Whether a merge must prove the head.</param>
    /// <returns>The summary after the move.</returns>
    public BoardCardProofSummary Moved(string from, string to, string? done, bool hasPr)
    {
        if (string.Equals(to, done, StringComparison.OrdinalIgnoreCase))
        {
            return !hasPr && Verdict == ProofVerdict.Fixed ? this with { TerminalProven = true } : this;
        }

        return string.Equals(from, done, StringComparison.OrdinalIgnoreCase) ? Reopened() : this;
    }
}
