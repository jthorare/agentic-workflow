using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Core.Boards;

/// <summary>The latest proof for one card, shared by the board projection and the numbers fold.</summary>
public sealed record BoardCardProofSummary(
    ProofVerdict Verdict, ProofKind Kind, string HeadCommit, string Digest, string Provenance, bool HasPictures,
    DateTimeOffset RecordedAt, ProofOutcome? PrimaryOutcome, int OutcomeCount, int ObjectiveCount, bool NeedsSubjectiveSignoff,
    string? SubjectiveApprovedBy, bool TerminalProven = false, string? MergedAtCommit = null)
{
    internal static BoardCardProofSummary From(BoardCardProofRecorded p, DateTimeOffset at) =>
        new(p.Verdict, p.Kind, p.HeadCommit, p.Digest, p.Provenance, p.HasPictures, at, p.PrimaryOutcome,
            p.OutcomeCount, p.ObjectiveCount, p.NeedsSubjectiveSignoff, p.SubjectiveApprovedBy);

    internal BoardCardProofSummary Merged(string? head) =>
        Verdict == ProofVerdict.Fixed && !string.IsNullOrWhiteSpace(head) && string.Equals(HeadCommit, head, StringComparison.OrdinalIgnoreCase)
            ? this with { TerminalProven = true, MergedAtCommit = head }
            : this;

    internal BoardCardProofSummary Reopened() => this with { TerminalProven = false, MergedAtCommit = null };

    internal BoardCardProofSummary Moved(bool wasDone, bool done, bool hasPr) =>
        wasDone && !done ? Reopened()
        : done && !hasPr && Verdict == ProofVerdict.Fixed ? this with { TerminalProven = true }
        : this;
}
