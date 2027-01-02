using System.Text.Json.Serialization;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PrimaryPr = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HeadCommit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProofOutcome? Outcome = null,
    int OutcomeCount = 0, bool HasPictures = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Provenance = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? RecordedAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProofVerdict? Verdict = null);
