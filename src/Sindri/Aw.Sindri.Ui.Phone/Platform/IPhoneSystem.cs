namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: the two things the app asks of the phone itself.</summary>
public interface IPhoneSystem
{
    /// <summary>Gets a value indicating whether the phone lets an app on the local network only after the person said yes. No phone tells the app what the person chose.</summary>
    public bool AsksForLocalNetwork { get; }

    /// <summary>Opens this app's page in the phone's Settings.</summary>
    public void OpenSettings();
}
