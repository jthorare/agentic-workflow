namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>What is special about the other side of a chat: the words that name it, and the code its source answers with.</summary>
/// <param name="Box">The message box's hint and name.</param>
/// <param name="Asks">That it waits for an answer only its terminal takes.</param>
/// <param name="Working">That it is working, above the messages; null when the page says so elsewhere.</param>
/// <param name="Waiting">That its chat is on the way.</param>
/// <param name="NoChat">That it has none.</param>
/// <param name="TapAgain">That its conversation changed, so one more tap sends.</param>
/// <param name="Lost">That a message may or may not be there.</param>
/// <param name="LookThere">That the computer can't tell, so the terminal does.</param>
/// <param name="PlaceRefused">The error code of a place in the conversation that can't be read back from.</param>
internal sealed record ChatSubject(
    string Box, string Asks, string? Working, string Waiting, string NoChat, string TapAgain, string Lost, string LookThere, string PlaceRefused)
{
    /// <summary>Gets a value indicating whether a message the computer can't tell about may be tapped again: its id keeps it from arriving twice.</summary>
    public bool RetriesUncertain { get; init; }

    /// <summary>Gets what VoiceOver calls the other side when it says something new.</summary>
    public string Name { get; init; } = "The agent";

    /// <summary>Gets the error code that says the id can't be used again, so the text may be there; null when there is none.</summary>
    public string? IdTooOld { get; init; }

    /// <summary>Gets a value indicating whether the page has a terminal to send a person to.</summary>
    public bool HasTerminal { get; init; } = true;

    /// <summary>Gets what says that older messages aren't on this page.</summary>
    public string Older => HasTerminal ? ChatWords.Older : ChatWords.OlderGone;

    /// <summary>Gets what says that a command isn't sent from here.</summary>
    public string NoCommands => HasTerminal ? ChatWords.OnlyThere : ChatWords.NoCommands;

    /// <summary>Gets what says that a text starting with '?' isn't sent from here.</summary>
    public string NoHelp => HasTerminal ? ChatWords.HelpOnlyThere : ChatWords.NoHelp;
}
