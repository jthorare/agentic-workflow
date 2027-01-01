namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Where a card leads to outside the Boards tab.</summary>
/// <param name="Terminal">Shows a session's terminal over the tabs, under a title.</param>
/// <param name="NeedsYou">The way to a question in Needs You.</param>
internal sealed record BoardDoors(Action<string, WallTarget> Terminal, NeedsYouDoor NeedsYou)
{
    /// <summary>Gets the owner check before a write that can't be taken back or that makes the computer act by itself. Without one, such a write is refused.</summary>
    internal BiometricGate? Gate { get; init; }

    /// <summary>Gets what shows a pull request in Reviews.</summary>
    internal Action<string, int> Review { get; init; } = static (_, _) => { };

    /// <summary>Gets a value indicating whether Reviews can show one now.</summary>
    internal Func<bool> CanReview { get; init; } = static () => false;

    /// <summary>Gets what starts a message to the Mate.</summary>
    internal Action<MatePromptContext> Mate { get; init; } = static _ => { };

    /// <summary>Gets what turns Sindri's refusal into words, as when the computer's Sindri is older than the phone.</summary>
    internal Func<Aw.Kernel.Error, string> Explain { get; init; } = static e => e.Message;
}
