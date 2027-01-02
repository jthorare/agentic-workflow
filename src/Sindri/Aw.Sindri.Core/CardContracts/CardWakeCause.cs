namespace Aw.Sindri.Core.CardContracts;

/// <summary>What woke the card's agent.</summary>
/// <param name="Source">'owner', 'phone', 'pr-event', 'mate' or 'workflow'; 'switched' for an agent that takes over from another one of the card.</param>
/// <param name="EventKey">The event's key, when there is one.</param>
/// <param name="Text">What the agent is told, already redacted, and fenced when it came from a PR or an issue.</param>
public sealed record CardWakeCause(string Source, string? EventKey, string Text);
