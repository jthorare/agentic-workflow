namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: the app's settings on the phone (NSUserDefaults on iOS). Never a place for a secret.</summary>
public interface IPhoneStore
{
    /// <summary>Reads what was kept.</summary>
    /// <returns>The data, or <see cref="PhoneData.New"/> when nothing was kept.</returns>
    public PhoneData Load();

    /// <summary>
    /// Replaces what is kept. It returns once the data is kept. It may be called on any thread while the link waits for it, so it must not wait for the UI thread.
    /// </summary>
    /// <param name="data">The new content.</param>
    public void Save(PhoneData data);

    /// <summary>Gets the folder that keeps what was typed into chats and not sent, or null on a phone that keeps none.</summary>
    public string? ChatFolder => null;

    /// <summary>Removes what the chats of one computer kept, as the computer is removed.</summary>
    /// <param name="computer">The computer's id.</param>
    public void ForgetChats(string computer)
    {
    }

    /// <summary>Removes what the card reply boxes of a computer keep: another Sindri answers under its name now.</summary>
    /// <param name="computer">The computer's id.</param>
    public void ForgetCards(string computer)
    {
    }
}
