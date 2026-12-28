namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>What GET /sindri/board-cards/{card}/proof answers: the card's check and its newest proof.</summary>
/// <param name="CheckHash">The check the card has now, or null.</param>
/// <param name="Proof">The newest proof, or null.</param>
/// <param name="Age">Whether the proof still speaks for the card: current, commit-changed, check-changed or commit-unknown; null without a proof.</param>
internal sealed record CardProofView(string? CheckHash = null, FixProofView? Proof = null, string? Age = null);
