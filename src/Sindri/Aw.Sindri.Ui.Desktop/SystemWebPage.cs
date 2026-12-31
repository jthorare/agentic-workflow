using Avalonia.Controls;
using Avalonia.Platform;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// One page in a <see cref="NativeWebView"/>. On Linux it is drawn offscreen, so Sindri's sheets and menus lie over it, and
/// <see cref="GtkPageSignals"/> decides where the page may go and tells how a load ended: the package itself calls every load a success.
/// What the page's scripts send (WebMessageReceived) is never listened to.
/// </summary>
internal sealed partial class SystemWebPage : IWebPage, IMarkablePage
{
    private readonly NativeWebView _view = new();
    private readonly Func<Uri, bool> _mayOpen;
    private Uri? _first;
    private GtkPageSignals? _signals;
    private bool _wasShown;

    /// <summary>Makes a page with nothing in it.</summary>
    /// <param name="mayOpen">Asked before every navigation, on Linux on GTK's thread.</param>
    internal SystemWebPage(Func<Uri, bool> mayOpen)
    {
        _mayOpen = mayOpen;
        _view.EnvironmentRequested += OnEnvironment;
        _view.AttachedToVisualTree += (_, _) => _wasShown = true;
        _view.AdapterCreated += (_, _) => Connect();
        _view.AdapterDestroyed += (_, _) => (_signals, _reads, _macReads) = (null, null, null);
        _view.ProcessTerminated += (_, _) => Tell(new WebPageEventArgs(WebPageStep.Crashed, address: null));
        if (!OperatingSystem.IsLinux())
        {
            // On Linux these two make GTK's thread wait for the UI thread, which freezes the app: GtkPageSignals answers there.
            _view.NavigationStarted += OnNavigation;
            _view.NewWindowRequested += OnNewWindow;
            _view.NavigationCompleted += OnCompleted;
        }
    }

    /// <inheritdoc />
    public event EventHandler<WebPageEventArgs>? Changed;

    /// <inheritdoc />
    public bool RequiresNativeOverlay => OperatingSystem.IsMacOS();

    /// <inheritdoc />
    public void ShowIn(Decorator place) => place.Child = _view;

    private bool IsReady { get; set; }

    /// <inheritdoc />
    public void Go(Uri address)
    {
        if (!_mayOpen(address))
        {
            Tell(new WebPageEventArgs(WebPageStep.Refused, address));
            return;
        }

        if (IsReady)
        {
            _view.Navigate(address);
        }
        else
        {
            _first = address;   // the engine starts when the surface enters a window
        }
    }

    /// <inheritdoc />
    public void Reload() => _ = _view.Refresh();

    /// <inheritdoc />
    /// <remarks>On Linux not through the view: its GoBack waits for GTK's thread, which may be waiting for this one.</remarks>
    public void Back()
    {
        if (_signals is { } signals)
        {
            signals.Back();
        }
        else if (!OperatingSystem.IsLinux())
        {
            _ = _view.GoBack();
        }
    }

    /// <inheritdoc />
    public void Forward()
    {
        if (_signals is { } signals)
        {
            signals.Forward();
        }
        else if (!OperatingSystem.IsLinux())
        {
            _ = _view.GoForward();
        }
    }

    /// <inheritdoc />
    /// <remarks>The view gave its engine to GTK's thread to destroy when it left the window. What that thread runs after it proves it is gone.</remarks>
    public Task Close()
    {
        IsReady = false;
        return _wasShown && OperatingSystem.IsLinux() ? GtkThread.Run(static () => { }) : Task.CompletedTask;
    }

    private static void OnEnvironment(object? sender, WebViewEnvironmentRequestedEventArgs e) =>
        ConfigureEnvironment(e);

    internal static void ConfigureEnvironment(WebViewEnvironmentRequestedEventArgs e) =>
        ConfigureEnvironment(e, MacWebViewUserAgent.Current);

    internal static void ConfigureEnvironment(WebViewEnvironmentRequestedEventArgs e, string macApplicationNameForUserAgent)
    {
        if (e is GtkWebViewEnvironmentRequestedEventArgs gtk)
        {
            gtk.ExperimentalOffscreen = true;
            gtk.EphemeralDataManager = true;   // nothing a page stores is written to disk
        }
        else if (e is AppleWKWebViewEnvironmentRequestedEventArgs apple)
        {
            apple.NonPersistentDataStore = true;   // nothing a page stores is written to disk
            apple.ApplicationNameForUserAgent = macApplicationNameForUserAgent;
        }
    }

    private void Connect()
    {
        if (OperatingSystem.IsLinux() && _view.TryGetPlatformHandle() is IGtkWebViewPlatformHandle { WebKitWebView: not 0 and var page })
        {
            _signals = new GtkPageSignals(page, _mayOpen, Tell);
            _signals.Connect();
            _reads = new GtkPageReads(page);
        }
        else if (OperatingSystem.IsMacOS() && _view.TryGetPlatformHandle() is IAppleWKWebViewPlatformHandle { WKWebView: not 0 and var macPage })
        {
            _macReads = new MacPageReads(macPage);
        }

        IsReady = true;
        if (_first is { } address)
        {
            _first = null;
            _view.Navigate(address);
        }
    }

    private void OnNavigation(object? sender, WebViewNavigationStartingEventArgs e)
    {
        e.Cancel = e.Request is not { } address || !_mayOpen(address);
        if (e.Cancel)
        {
            Tell(new WebPageEventArgs(WebPageStep.Refused, e.Request));
        }
    }

    // There is one page: a link to a new window opens in it.
    private void OnNewWindow(object? sender, WebViewNewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (e.Request is { } address)
        {
            Go(address);
        }
    }

    private void OnCompleted(object? sender, WebViewNavigationCompletedEventArgs e)
    {
        Tell(new WebPageEventArgs(e.IsSuccess ? WebPageStep.Arrived : WebPageStep.Failed, e.Request) { CanGoBack = _view.CanGoBack, CanGoForward = _view.CanGoForward });
        Tell(new WebPageEventArgs(WebPageStep.Finished, e.Request));
    }

    private void Tell(WebPageEventArgs step) => Changed?.Invoke(this, step);
}
