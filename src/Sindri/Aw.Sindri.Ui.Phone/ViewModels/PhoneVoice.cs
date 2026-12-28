namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the app says through VoiceOver. The same words are not said twice in a short time, whoever asks.</summary>
/// <param name="announce">The phone's way to say it: the words, and whether they cut off what is being said.</param>
/// <param name="clock">Times how soon the same words may be said again.</param>
internal sealed class PhoneVoice(Action<string, bool> announce, TimeProvider clock)
{
    private static readonly TimeSpan _again = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, DateTimeOffset> _said = new(StringComparer.Ordinal);

    /// <summary>Gets the clock.</summary>
    internal TimeProvider Clock => clock;

    /// <summary>Says a sentence.</summary>
    /// <param name="words">The sentence.</param>
    /// <param name="urgent">True to cut off what is being said.</param>
    internal void Say(string words, bool urgent)
    {
        var now = clock.GetUtcNow();
        foreach (var old in _said.Where(said => now - said.Value >= _again).Select(static said => said.Key).ToArray())
        {
            _ = _said.Remove(old);
        }

        if (_said.TryAdd(words, now))
        {
            announce(words, urgent);
        }
    }
}
