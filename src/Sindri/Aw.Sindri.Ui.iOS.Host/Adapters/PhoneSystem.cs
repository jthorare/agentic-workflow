using System.Net;
using System.Net.NetworkInformation;
using Aw.Sindri.Ui.Phone.Platform;
using CoreFoundation;
using Network;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>What the iPhone itself allows, its Settings, its network, and two of its Accessibility settings.</summary>
#pragma warning disable CA1001 // why: one object for as long as the app runs, and iOS ends the monitor with the app
internal sealed class PhoneSystem : IPhoneSystem
#pragma warning restore CA1001
{
    private readonly NWPathMonitor _paths = new();
    private readonly NetworkShape _shape = new();

    /// <summary>Starts to watch the network and the settings. The answers come on the UI thread.</summary>
    internal PhoneSystem()
    {
        _paths.SetQueue(DispatchQueue.MainQueue);
        _paths.SnapshotHandler = Changed;
        _paths.Start();
        var center = NSNotificationCenter.DefaultCenter;

        // why: the center holds on to each, for as long as the app runs
        _ = center.AddObserver(UIView.DarkerSystemColorsStatusDidChangeNotification, _ => LookChanged?.Invoke(this, EventArgs.Empty));
        _ = center.AddObserver(UIView.ReduceMotionStatusDidChangeNotification, _ => LookChanged?.Invoke(this, EventArgs.Empty));
    }

    /// <inheritdoc />
    public bool HasNetwork => _shape.HasNetwork;

    /// <inheritdoc />
    /// <remarks>'j' is the hour in the clock the person chose. A 24 hour one is written H or k; the part of the day is not always written 'a'.</remarks>
    public bool Uses24HourClock => NSDateFormatter.GetDateFormatFromTemplate("j", 0, NSLocale.CurrentLocale).AsSpan().IndexOfAny('H', 'k') >= 0;

    /// <inheritdoc />
    /// <remarks>'M' and 'L' are both the month.</remarks>
    public bool DayBeforeMonth
    {
        get
        {
            var order = NSDateFormatter.GetDateFormatFromTemplate("dMMM", 0, NSLocale.CurrentLocale).AsSpan();
            return order.IndexOf('d') < order.IndexOfAny('M', 'L');
        }
    }

    /// <inheritdoc />
    public event EventHandler? NetworkChanged;

    /// <inheritdoc />
    public bool MoreContrast => UIAccessibility.DarkerSystemColorsEnabled;

    /// <inheritdoc />
    public bool LessMotion => UIAccessibility.IsReduceMotionEnabled;

    /// <inheritdoc />
    public event EventHandler? LookChanged;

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

    /// <inheritdoc />
    /// <remarks>
    /// Avalonia 12.1.6 posts no such notification and gives the app no element of a control, so the title's element is looked for by its id. With none
    /// found, VoiceOver takes the first element of the screen.
    /// </remarks>
    public void PageChanged()
    {
        if (!UIAccessibility.IsVoiceOverRunning)
        {
            return;
        }

        var title = UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIWindowScene>()
            .SelectMany(static scene => scene.Windows)
            .Select(static window => window.RootViewController?.View)
            .OfType<IUIAccessibilityContainer>()
            .Select(Title)
            .FirstOrDefault(static found => found is not null);
        UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, title);
    }

    // the id HomeView.axaml gives the title of the page that is up; a hidden one has no element
    private static UIAccessibilityElement? Title(IUIAccessibilityContainer container)
    {
        var count = container.AccessibilityElementCount();
        for (nint i = 0; i < count; i++)
        {
            var child = container.GetAccessibilityElementAt(i);
            if (child is UIAccessibilityElement element && string.Equals(element.AccessibilityIdentifier, "PageTitle", StringComparison.Ordinal))
            {
                return element;
            }

            if (child is IUIAccessibilityContainer inner && Title(inner) is { } found)
            {
                return found;
            }
        }

        return null;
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
        var gateways = new List<string>();
        path.EnumerateGateways(one =>
        {
            if (one.Address is { } address)
            {
                gateways.Add(address);
            }

            return true;
        });
        if (_shape.Changed(path.Status == NWPathStatus.Satisfied, interfaces, Addresses(NetworkShape.InUse(interfaces)), gateways))
        {
            NetworkChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // The path names no addresses, so they are read from the interfaces in use. Reading them asks for no permission.
    private static List<IPAddress>? Addresses(IReadOnlyList<string> names)
    {
        try
        {
            return [.. NetworkInterface.GetAllNetworkInterfaces()
                .Where(one => names.Contains(one.Name, StringComparer.Ordinal))
                .SelectMany(one => one.GetIPProperties().UnicastAddresses)
                .Select(one => one.Address)];
        }
        catch (NetworkInformationException)
        {
            return null; // not read is not gone
        }
    }
}
