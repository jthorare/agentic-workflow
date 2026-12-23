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
}
