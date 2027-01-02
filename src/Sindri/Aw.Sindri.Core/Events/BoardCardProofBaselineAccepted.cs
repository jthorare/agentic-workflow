using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A person made a screen's new picture the one to compare with.</summary>
/// <param name="Card">The card whose proof has the picture.</param>
/// <param name="HeadCommit">The commit it shows.</param>
/// <param name="BaselineKey">The screen's name.</param>
/// <param name="BaselineSha256">The picture's SHA-256.</param>
/// <param name="PreviousBaselineSha256">The SHA-256 of the picture it replaced; null for the first one.</param>
/// <param name="DiffScore">How much of the screen changed.</param>
/// <param name="Actor">Who accepted it.</param>
public sealed record BoardCardProofBaselineAccepted(
    BoardCardId Card, string HeadCommit, string BaselineKey, string BaselineSha256, string? PreviousBaselineSha256, double? DiffScore, string Actor);
