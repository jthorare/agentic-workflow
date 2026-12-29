namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Where a card leads to outside the Boards tab.</summary>
/// <param name="Terminal">Shows a session's terminal over the tabs, under a title.</param>
/// <param name="NeedsYou">The way to a question in Needs You.</param>
internal sealed record BoardDoors(Action<string, WallTarget> Terminal, NeedsYouDoor NeedsYou)
{
    /// <summary>Gets what a card's reply box keeps over a restart, by the card's id. Null keeps nothing.</summary>
    public Func<string, ICardMemory?> CardMemory { get; init; } = static _ => null;
}
