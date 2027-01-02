using Avalonia;
using Avalonia.iOS;
using Aw.Sindri.Ui.iOS.Host.Adapters;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Phone.Widgets;
using UserNotifications;

namespace Aw.Sindri.Ui.iOS.Host;

/// <summary>Starts the phone app and tells it when it leaves the screen, when it is back and how big the person wants text.</summary>
[Register("AppDelegate")]
internal sealed class AppDelegate : AvaloniaAppDelegate<PhoneApp>
{
    private const double BodySize = 17;

    private readonly List<NSObject> _watches = [];
    private readonly PhoneNotices _notices = Intents.IntentNativeBridge.Notices;
    private PhoneApp? _app;
    private SwitcherCover? _cover;
#pragma warning disable CA2213 // why: iOS holds it weakly and calls it as long as the app runs; the app delegate is never disposed before that
    private NoticeTaps? _taps;
#pragma warning restore CA2213

#pragma warning disable IDE0060 // why: iOS calls these by their selector and fixes the parameters
#pragma warning disable MA0155 // why: iOS waits for the handler, not for a task; an error has to end the app
    /// <summary>iOS answers the registration with this phone's address.</summary>
    [Export("application:didRegisterForRemoteNotificationsWithDeviceToken:")]
    public void Registered(UIApplication application, NSData deviceToken) => _notices.Registered(deviceToken);

    /// <summary>iOS could not get an address. Its reason is not kept.</summary>
    [Export("application:didFailToRegisterForRemoteNotificationsWithError:")]
    public void NotRegistered(UIApplication application, NSError error) => _notices.Registered(token: null);

    /// <summary>A computer says, without showing anything, that something changed there: the widgets read it again.</summary>
    [Export("application:didReceiveRemoteNotification:fetchCompletionHandler:")]
    public async void Pushed(UIApplication application, NSDictionary userInfo, Action<UIBackgroundFetchResult> completionHandler)
    {
        var result = WidgetPushResult.Failed;
        try
        {
            result = _app is { Intents: { } host, Notices: { } notices } && IsSilent(userInfo)
                ? await host.Pushed(application.ProtectedDataAvailable, Text(userInfo, "open"), notices.ComputerOf).ConfigureAwait(true)
                : WidgetPushResult.NoData;
        }
        finally
        {
            completionHandler(result switch
            {
                WidgetPushResult.NewData => UIBackgroundFetchResult.NewData,
                WidgetPushResult.Failed => UIBackgroundFetchResult.Failed,
                WidgetPushResult.NoData => UIBackgroundFetchResult.NoData,
                _ => UIBackgroundFetchResult.NoData,
            });
        }
    }
#pragma warning restore MA0155
#pragma warning restore IDE0060

    private static bool IsSilent(NSDictionary fields)
    {
        using var aps = new NSString("aps");
        using var available = new NSString("content-available");
        return (fields.ObjectForKey(aps) as NSDictionary)?.ObjectForKey(available) is NSNumber { Int32Value: 1 };
    }

    private static string? Text(NSDictionary fields, string name)
    {
        using var key = new NSString(name);
        return (fields.ObjectForKey(key) as NSString)?.ToString();
    }

    /// <inheritdoc />
    protected override AppBuilder CreateAppBuilder()
    {
        var app = Intents.IntentNativeBridge.CreateApp();
        _app = app;

        // Set before the launch ends: iOS hands over the tap or the reply that started the app right after it.
        _taps = new NoticeTaps(app.Notices ?? throw new InvalidOperationException("the app was made without ports"));
        UNUserNotificationCenter.Current.Delegate = _taps;
        _cover = new SwitcherCover(new CoverViews(() => app.Canvas), app.Drawn);
        Watch();
        return AppBuilder.Configure(() => app).UseiOS();
    }

    /// <inheritdoc />
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        var made = base.CustomizeAppBuilder(builder).WithInterFont();
#if DEBUG
        made = Fixtures.DebugStart.Customize(made);
#endif
        return made;
    }

    // Avalonia keeps the launch call for itself, so this listens for what iOS tells about it. "Did enter background" and not "will resign active": Face ID's own
    // sheet takes the focus, and the app must not lock itself then.
    private void Watch()
    {
        var center = NSNotificationCenter.DefaultCenter;
        _watches.Add(center.AddObserver(UIApplication.DidFinishLaunchingNotification, _ => Started()));
        _watches.Add(center.AddObserver(UIApplication.DidEnterBackgroundNotification, _ => Leave(UIApplication.SharedApplication)));
        _watches.Add(center.AddObserver(UIApplication.WillEnterForegroundNotification, _ => Return()));
        _watches.Add(center.AddObserver(UIApplication.DidBecomeActiveNotification, _ => FollowDoor()));
        _watches.Add(center.AddObserver(WidgetDoors.Left, _ => FollowDoor()));
        // why: iOS also starts the app behind the screen for Siri, and then it must not connect by itself. After the widget's door, which comes first
        _watches.Add(center.AddObserver(UIApplication.DidBecomeActiveNotification, _ => _app?.Launched()));
        _watches.Add(center.AddObserver(UIApplication.ContentSizeCategoryChangedNotification, _ => ScaleText()));
    }

    private void Started()
    {
        ScaleText();
#if DEBUG
        Fixtures.DebugStart.Show(_app);
#endif
    }

#pragma warning disable MA0155 // why: iOS calls these and waits for no task; an error in them has to end the app, not vanish in a dropped task
    // iOS takes the app switcher's picture when this call returns, and Avalonia draws no frame before that: the cover goes up in this call, before any wait.
    // iOS also stops the app a few seconds later unless it asks for time: the links close and the password goes first.
    private async void Leave(UIApplication application)
    {
        if (_app is null || _cover is null)
        {
            return;
        }

        var task = UIApplication.BackgroundTaskInvalid;
        task = application.BeginBackgroundTask(EndTask);
        try
        {
            await _cover.Leave(_app.Leave).ConfigureAwait(true);
            await (_app.Intents?.RefreshAfterLeaving() ?? Task.CompletedTask).ConfigureAwait(true);
        }
        finally
        {
            EndTask();
        }

        void EndTask()
        {
            var id = Interlocked.Exchange(ref task, UIApplication.BackgroundTaskInvalid);
            if (id != UIApplication.BackgroundTaskInvalid)
            {
                application.EndBackgroundTask(id);
            }
        }
    }

    private async void Return()
    {
        if (_app is not null && _cover is not null)
        {
            await _cover.Return(_app.Return).ConfigureAwait(true);
        }
    }

    // A widget's button: iOS may run its intent before or after the app is in front, so both moments look.
    private async void FollowDoor()
    {
        if (_app?.Intents is { } host)
        {
            await WidgetDoors.Follow(host).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155

    private void ScaleText() => _app?.ScaleText(UIFontMetrics.DefaultMetrics.GetScaledValue((nfloat)BodySize) / BodySize);
}
