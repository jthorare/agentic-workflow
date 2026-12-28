namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a card's reply box keeps.</summary>
/// <param name="Draft">The text in the box.</param>
/// <param name="TypedFor">The agent it was typed for.</param>
/// <param name="Tries">The sends that aren't settled.</param>
internal sealed record KeptCard(string Draft, string? TypedFor, IReadOnlyList<KeptCardTry> Tries);
