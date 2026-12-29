namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: what the app asks of the phone itself.</summary>
public interface IPhoneSystem
{
    /// <summary>Gets a value indicating whether the phone lets an app on the local network only after the person said yes. No phone tells the app what the person chose.</summary>
    public bool AsksForLocalNetwork { get; }

    /// <summary>Gets a value indicating whether the phone has a network now. It chooses words only: no dial waits for it or is held back by it.</summary>
    public bool HasNetwork { get; }

    /// <summary>Gets a value indicating whether the phone shows the time with 24 hours, as its settings are now.</summary>
    public bool Uses24HourClock { get; }

    /// <summary>Gets a value indicating whether the phone's region writes the day before the month, as its settings are now.</summary>
    public bool DayBeforeMonth { get; }

    /// <summary>Raised on the UI thread when the phone has another network that can be used. It may also be raised when nothing changed for the app.</summary>
    public event EventHandler? NetworkChanged;

    /// <summary>Gets a value indicating whether the phone's Increase Contrast is on.</summary>
    public bool MoreContrast { get; }

    /// <summary>Gets a value indicating whether the phone's Reduce Motion is on.</summary>
    public bool LessMotion { get; }

    /// <summary>Raised on the UI thread when one of the two settings above changes.</summary>
    public event EventHandler? LookChanged;

    /// <summary>Opens this app's page in the phone's Settings.</summary>
    public void OpenSettings();

    /// <summary>Has VoiceOver speak a sentence once. Without VoiceOver nothing happens.</summary>
    /// <param name="words">The sentence.</param>
    /// <param name="interrupts">True to cut off what is being said; false to wait for its end.</param>
    public void Announce(string words, bool interrupts);

    /// <summary>Has VoiceOver move to the title of the page that is now up. Without VoiceOver nothing happens.</summary>
    public void PageChanged();
}
