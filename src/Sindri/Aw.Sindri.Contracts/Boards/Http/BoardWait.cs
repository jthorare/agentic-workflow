namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Waits of one kind.</summary>
/// <param name="Count">How many.</param>
/// <param name="MedianSeconds">The median; null with no wait.</param>
/// <param name="LongestSeconds">The longest; null with no wait.</param>
public sealed record BoardWait(int Count, long? MedianSeconds, long? LongestSeconds);
