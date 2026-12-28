namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>A fault that reached a card.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Line">What happened, for the person.</param>
internal sealed record FaultSent(string Card, string Line);
