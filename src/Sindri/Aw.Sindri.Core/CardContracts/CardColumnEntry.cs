namespace Aw.Sindri.Core.CardContracts;

/// <summary>One stay of a card in a column.</summary>
/// <param name="Column">The column.</param>
/// <param name="Entry">A number that differs for every time the card entered a column.</param>
public sealed record CardColumnEntry(string Column, long Entry);
