namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the buttons of a card do.</summary>
/// <param name="Move">Moves it to a column.</param>
/// <param name="Terminal">Shows its agent's terminal.</param>
/// <param name="NeedsYou">Shows Needs You, at one row when it is known.</param>
internal sealed record CardTaps(Func<PhoneBoardCard, string, Task> Move, Action<PhoneBoardCard> Terminal, Action<string?> NeedsYou);
