namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the app says through VoiceOver.</summary>
/// <param name="announce">The phone's way to say it: the words, and whether they cut off what is being said.</param>
/// <param name="clock">Times how soon the same words may be said again.</param>
internal sealed class PhoneVoice(Action<string, bool> announce, TimeProvider clock)
{
    /// <summary>Gets the clock.</summary>
    internal TimeProvider Clock => clock;

    /// <summary>Says a sentence.</summary>
    /// <param name="words">The sentence.</param>
    /// <param name="urgent">True to cut off what is being said.</param>
    internal void Say(string words, bool urgent) => announce(words, urgent);
}
