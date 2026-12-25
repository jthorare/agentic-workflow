namespace Aw.Sindri.Core.Boards;

/// <summary>One move of a card in the period.</summary>
internal sealed record BoardNumbersMove(string From, string To, string Actor, DateTimeOffset At);
