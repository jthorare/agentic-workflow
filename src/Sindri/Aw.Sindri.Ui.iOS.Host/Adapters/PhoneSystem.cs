using Aw.Sindri.Ui.Phone.Platform;
using CoreFoundation;
using Network;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>What the iPhone itself allows, its Settings, and its network.</summary>
#pragma warning disable CA1001 // why: one object for as long as the app runs, and iOS ends the monitor with the app
internal sealed class PhoneSystem : IPhoneSystem
#pragma warning restore CA1001
{
    private readonly NWPathMonitor _paths = new();
    private readonly NetworkShape _shape = new();

    /// <summary>Starts to watch the network. The answers come on the UI thread.</summary>
    internal PhoneSystem()
    {
        _paths.SetQueue(DispatchQueue.MainQueue);
        _paths.SnapshotHandler = Changed;
        _paths.Start();
    }

    /// <inheritdoc />
    public bool HasNetwork => _shape.HasNetwork;

    /// <inheritdoc />
    public event EventHandler? NetworkChanged;

    /// <inheritdoc />
    /// <remarks>iOS has no call that says what the person chose, so the "Can't reach" screen names it as one possible cause.</remarks>
    public bool AsksForLocalNetwork => true;

    /// <inheritdoc />
    public void OpenSettings()
    {
        using var settings = new NSUrl(UIApplication.OpenSettingsUrlString);
        UIApplication.SharedApplication.OpenUrl(settings, new UIApplicationOpenUrlOptions(), completion: null);
    }

    /// <inheritdoc />
    public void Announce(string words, bool interrupts)
    {
        // why: Avalonia 12.1.6 on iOS reads no LiveSetting, so VoiceOver is told here
        using var queued = NSNumber.FromBoolean(!interrupts);
        using var how = NSDictionary.FromObjectAndKey(queued, UIView.SpeechAttributeQueueAnnouncement);
        using var said = new NSAttributedString(words, how);
        UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, said);
    }

    // iOS tells the path at the start and on each change of it, also one that changes nothing for a tunnel.
    private void Changed(NWPath path)
    {
        var interfaces = new List<string>();
        path.EnumerateInterfaces(one =>
        {
            interfaces.Add($"{one.Name}/{one.InterfaceType}");
            return true; // go on to the next one
        });
        if (_shape.Changed(path.Status == NWPathStatus.Satisfied, interfaces))
        {
            NetworkChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
