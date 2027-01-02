using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What one card proved.</summary>
/// <param name="Card">The card.</param>
/// <param name="CardTitle">Its title.</param>
/// <param name="Column">Its column.</param>
/// <param name="Finished">True when the card was archived as finished.</param>
/// <param name="Status">Whether it is proven now.</param>
/// <param name="PrimaryPr">Its pull request, or null.</param>
/// <param name="HeadCommit">The commit the proof is of, or null without a proof.</param>
/// <param name="Outcome">The proof's first comparison, or null.</param>
/// <param name="OutcomeCount">How many comparisons the proof holds.</param>
/// <param name="HasPictures">Whether the proof has pictures.</param>
/// <param name="Provenance">Who collected the proof, or null without one.</param>
/// <param name="RecordedAt">When it was recorded, or null without one.</param>
/// <param name="Verdict">What the proof found, or null without one.</param>
public sealed record BoardCardOutcome(BoardCardId Card, string CardTitle, string Column, bool Finished, BoardProofStatus Status,
    string? PrimaryPr = null,
    string? HeadCommit = null,
    ProofOutcome? Outcome = null,
    int OutcomeCount = 0, bool HasPictures = false,
    string? Provenance = null,
    DateTimeOffset? RecordedAt = null,
    ProofVerdict? Verdict = null);
