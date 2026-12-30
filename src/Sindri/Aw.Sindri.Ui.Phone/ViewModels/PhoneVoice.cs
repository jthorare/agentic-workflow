namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the app says through VoiceOver. An answer to a press is always said; a mark is not said when the same words were just said.</summary>
/// <param name="announce">The phone's way to say it: the words, and whether they cut off what is being said.</param>
/// <param name="clock">Times how soon the same words may be said again.</param>
internal sealed class PhoneVoice(Action<string, bool> announce, TimeProvider clock)
{
    private static readonly TimeSpan _again = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, DateTimeOffset> _said = new(StringComparer.Ordinal);

    /// <summary>Gets the clock.</summary>
    internal TimeProvider Clock { get; } = clock;

    /// <summary>Says the answer to a press, also when the same words were just said.</summary>
    /// <param name="words">The sentence.</param>
    /// <param name="urgent">True to cut off what is being said.</param>
    internal void Say(string words, bool urgent)
    {
        _said[words] = Forget();
        announce(words, urgent);
    }

    /// <summary>Says what a marked text shows now, unless the same words were just said.</summary>
    /// <param name="words">The words.</param>
    /// <param name="urgent">True to cut off what is being said.</param>
    internal void SayMarked(string words, bool urgent)
    {
        if (_said.TryAdd(words, Forget()))
        {
            announce(words, urgent);
        }
    }

    // Drops what was said long enough ago, and gives the time.
    private DateTimeOffset Forget()
    {
        var now = Clock.GetUtcNow();
        foreach (var old in _said.Where(said => now - said.Value >= _again).Select(static said => said.Key).ToArray())
        {
            _ = _said.Remove(old);
        }

        return now;
    }
}
