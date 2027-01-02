using System.Text.Json.Serialization;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>The board's copy of a proof. Only the primary comparison travels in the ledger.</summary>
public sealed record BoardCardProofRecorded(
    BoardCardId Card, BoardId Board, ProofKind Kind, string HeadCommit, string Digest, ProofVerdict Verdict,
    ProofOutcome? PrimaryOutcome, int OutcomeCount, int ObjectiveCount, bool HasPictures, string EvidenceRef, string Provenance,
    bool NeedsSubjectiveSignoff, string? SubjectiveApprovedBy, DateTimeOffset? SubjectiveApprovedAt, string Actor)
{
    /// <summary>The screens of the proof; null for a proof without any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ProofVisualBaselineSummary>? VisualBaselines { get; init; }
}
