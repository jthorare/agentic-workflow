namespace Aw.Sindri.Features.Mate;

/// <summary>What <see cref="MateHandoff"/> read.</summary>
/// <param name="Text">The text for the next agent.</param>
/// <param name="Unanswered">The id of the owner's message without an answer, or null.</param>
/// <param name="Resets">What the agent said about when its limit ends, such as 'resets 5pm (UTC)', or null.</param>
internal sealed record MateLeft(string Text, string? Unanswered, string? Resets);
