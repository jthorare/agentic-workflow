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
    private bool _first = true;

    /// <summary>Starts to watch the network. The answers come on the UI thread.</summary>
    internal PhoneSystem()
    {
        _paths.SetQueue(DispatchQueue.MainQueue);
        _paths.SnapshotHandler = Changed;
        _paths.Start();
    }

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

    // iOS tells the path once at the start, then on each change. A path that can't be used has nothing to dial over, so only a usable one is passed on.
    private void Changed(NWPath path)
    {
        var first = _first;
        _first = false;
        if (!first && path.Status == NWPathStatus.Satisfied)
        {
            NetworkChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
