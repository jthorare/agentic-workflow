namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A step of the card's run waits for the card's agent (issue 6886).</summary>
/// <param name="Reason">The sentence of <c>Launch.CardWaits</c> that says for what.</param>
/// <param name="Since">When the step began to wait.</param>
public sealed record BoardCardSeatWait(string Reason, DateTimeOffset Since);
