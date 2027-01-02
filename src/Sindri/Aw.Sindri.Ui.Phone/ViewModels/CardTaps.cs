namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the buttons of a card do.</summary>
/// <param name="Move">Moves it to a column.</param>
/// <param name="Terminal">Shows its agent's terminal.</param>
/// <param name="NeedsYou">Shows Needs You, at one row when it is known.</param>
internal sealed record CardTaps(Func<PhoneBoardCard, string, Task> Move, Action<PhoneBoardCard> Terminal, Action<string?> NeedsYou)
{
    /// <summary>Gets what finds a card's agent and shows its session.</summary>
    internal Func<PhoneBoardCard, Task> Agent { get; init; } = static _ => Task.CompletedTask;

    /// <summary>Gets what opens a sheet about a card.</summary>
    internal Action<PhoneBoardCard, CardSheetKind> Sheet { get; init; } = static (_, _) => { };

    /// <summary>Gets what takes a card out of automation, or puts it back.</summary>
    internal Func<PhoneBoardCard, Task> HandsOff { get; init; } = static _ => Task.CompletedTask;

    /// <summary>Gets what shows its pull request in Reviews.</summary>
    internal Action<CardPull> Review { get; init; } = static _ => { };

    /// <summary>Gets a value indicating whether Reviews can show one.</summary>
    internal Func<bool> CanReview { get; init; } = static () => false;

    /// <summary>Gets what starts a message to the Mate about a card.</summary>
    internal Action<PhoneBoardCard> Mate { get; init; } = static _ => { };
}
