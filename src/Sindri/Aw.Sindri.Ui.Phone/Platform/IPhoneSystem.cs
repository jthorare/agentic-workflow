namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: the two things the app asks of the phone itself.</summary>
public interface IPhoneSystem
{
    /// <summary>Gets a value indicating whether the phone is known to keep this app off the local network. False when it can't tell.</summary>
    public bool LocalNetworkDenied { get; }

    /// <summary>Opens this app's page in the phone's Settings.</summary>
    public void OpenSettings();
}
