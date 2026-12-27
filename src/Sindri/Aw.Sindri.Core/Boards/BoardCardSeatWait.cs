namespace Aw.Sindri.Core.Boards;

/// <summary>A step of the card's run waits for the card's agent (issue 6886).</summary>
/// <param name="Reason">The sentence of <see cref="Launch.CardWaits"/> that says for what.</param>
/// <param name="Since">When the step began to wait.</param>
public sealed record BoardCardSeatWait(string Reason, DateTimeOffset Since);
