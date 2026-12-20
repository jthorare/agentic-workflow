using Aw.Sindri.Ui.Phone.Platform;
using Foundation;
using UIKit;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>What the iPhone itself allows, and its Settings.</summary>
internal sealed class PhoneSystem : IPhoneSystem
{
    /// <inheritdoc />
    /// <remarks>iOS has no call that says whether Local Network is off for an app, so this never claims it. The unreachable screen shows instead.</remarks>
    public bool LocalNetworkDenied => false;

    /// <inheritdoc />
    public void OpenSettings()
    {
        using var settings = new NSUrl(UIApplication.OpenSettingsUrlString);
        UIApplication.SharedApplication.OpenUrl(settings, new UIApplicationOpenUrlOptions(), completion: null);
    }
}
