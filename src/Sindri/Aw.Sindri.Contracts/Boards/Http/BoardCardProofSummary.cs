using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The latest proof for one card, shared by the board projection and the numbers fold.</summary>
public sealed record BoardCardProofSummary(
    ProofVerdict Verdict, ProofKind Kind, string HeadCommit, string Digest, string Provenance, bool HasPictures,
    DateTimeOffset RecordedAt, ProofOutcome? PrimaryOutcome, int OutcomeCount, int ObjectiveCount, bool NeedsSubjectiveSignoff,
    string? SubjectiveApprovedBy, bool TerminalProven = false, string? MergedAtCommit = null)
{
    /// <summary>The proof's screens, or null when it has none.</summary>
    public IReadOnlyList<ProofVisualBaselineSummary>? VisualBaselines { get; init; }
}
