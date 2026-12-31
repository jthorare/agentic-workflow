namespace Aw.Sindri.Contracts.Boards;

/// <summary>A step of the card's run waits for the card's agent, as the board read says it.</summary>
/// <param name="Reason">The sentence that says for what.</param>
/// <param name="Since">When the step began to wait.</param>
public sealed record BoardCardSeatWaitView(string Reason, DateTimeOffset Since);
