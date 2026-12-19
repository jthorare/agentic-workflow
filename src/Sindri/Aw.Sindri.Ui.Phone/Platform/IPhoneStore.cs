namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: the app's settings on the phone (NSUserDefaults on iOS). Never a place for a secret.</summary>
public interface IPhoneStore
{
    /// <summary>Reads what was kept.</summary>
    /// <returns>The data, or <see cref="PhoneData.New"/> when nothing was kept.</returns>
    public PhoneData Load();

    /// <summary>Replaces what is kept.</summary>
    /// <param name="data">The new content.</param>
    public void Save(PhoneData data);
}
