using Avalonia;
using Avalonia.iOS;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.iOS.Host;

/// <summary>Starts the phone app and tells it when it leaves the screen, when it is back and how big the person wants text.</summary>
[Register("AppDelegate")]
internal sealed class AppDelegate : AvaloniaAppDelegate<PhoneApp>
{
    private const double BodySize = 17;

    private readonly List<NSObject> _watches = [];
    private PhoneApp? _app;

    /// <inheritdoc />
    protected override AppBuilder CreateAppBuilder()
    {
        _app = new PhoneApp(Composition.Ports());
        Watch();
        return AppBuilder.Configure(() => _app).UseiOS();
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
    // iOS stops the app a few seconds after this call unless it asks for time: the links close and the password goes first.
    private async void Leave(UIApplication application)
    {
        if (_app is null)
        {
            return;
        }

        var task = UIApplication.BackgroundTaskInvalid;
        task = application.BeginBackgroundTask(EndTask);
        try
        {
            await _app.Leave().ConfigureAwait(true);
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
        if (_app is not null)
        {
            await _app.Return().ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155

    private void ScaleText() => _app?.ScaleText(UIFontMetrics.DefaultMetrics.GetScaledValue((nfloat)BodySize) / BodySize);
}
