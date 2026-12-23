using Aw.Sindri.Ui.Phone.Platform;
using Foundation;
using UIKit;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>What the iPhone itself allows, and its Settings.</summary>
internal sealed class PhoneSystem : IPhoneSystem
{
    /// <inheritdoc />
    /// <remarks>iOS has no call that says what the person chose, so the "Can't reach" screen names it as one possible cause.</remarks>
    public bool AsksForLocalNetwork => true;

    /// <inheritdoc />
    public void OpenSettings()
    {
        using var settings = new NSUrl(UIApplication.OpenSettingsUrlString);
        UIApplication.SharedApplication.OpenUrl(settings, new UIApplicationOpenUrlOptions(), completion: null);
    }
}
