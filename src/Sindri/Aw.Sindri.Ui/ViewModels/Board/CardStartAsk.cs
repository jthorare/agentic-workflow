namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What goes with the start of a card.</summary>
/// <param name="Say">The text to send; empty for none.</param>
/// <param name="Agent">The agent picked in the Add card form, whose card has no seat to read yet; null leaves it to the opened card's list.</param>
internal sealed record CardStartAsk(string Say, string? Agent = null);
