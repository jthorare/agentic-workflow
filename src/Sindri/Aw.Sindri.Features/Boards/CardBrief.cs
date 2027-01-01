namespace Aw.Sindri.Features.Boards;

/// <summary>A brief that goes with a text.</summary>
/// <param name="Text">What the prompt hook prints.</param>
/// <param name="Entry">The stay in the column.</param>
/// <param name="Once">True for a column without a skill: no later text of this stay brings it again.</param>
internal sealed record CardBrief(string Text, long Entry, bool Once);
