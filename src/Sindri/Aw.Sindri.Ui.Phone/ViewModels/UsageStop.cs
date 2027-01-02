namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One agent that is out of usage.</summary>
/// <param name="Name">Who stopped.</param>
/// <param name="Line">At which limit it stopped and when that resets, with times in the phone's zone; null when Sindri's title is the name alone.</param>
/// <param name="Session">The agent's live session, or null when Sindri lists none that is surely its own.</param>
/// <param name="Open">What a tap does: it opens the session, or the Wall when there is none to open.</param>
internal sealed record UsageStop(string Name, string? Line, WallTarget? Session, PhoneCommand Open)
{
    /// <summary>Gets what a screen reader says.</summary>
    public string Spoken => (Line is null ? Name : $"{Name}, {Line}") + (Session is null ? ". Opens the Wall" : ". Opens the agent");
}
