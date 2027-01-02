namespace Aw.Sindri.Contracts.Boards;

/// <summary>One agent a person can choose for a card's next Start, and why it can't be picked on that computer (issue 6916).</summary>
public sealed record CardSeatChoiceView(string Id = "", string Name = "", bool Picked = false, string? Missing = null);
