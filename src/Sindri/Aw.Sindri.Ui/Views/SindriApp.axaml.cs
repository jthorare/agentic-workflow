using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Theme;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Layout;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Views;

/// <summary>
/// The Sindri app: the theme, and on a desktop the shell window following the control plane (UI spec §3.2, §15). A head
/// creates it with <see cref="Create(SindriPlatform, TimeProvider)"/>, passing its platform adapters; the parameterless
/// constructor (theme only) is for the XAML loader and headless view tests. The platform wiring (tray, single instance,
/// close-to-tray) is another part of this class, which receives the window through ShellOpened.
/// </summary>
public sealed partial class SindriApp : Application, IDisposable
{
    private readonly Preferences? _preferences;
    private readonly TimeProvider? _clock;
    private InstanceListener? _listener;
    private readonly CancellationTokenSource _listening = new();
    private int _disposed;

    /// <summary>
    /// The exit code when the app failed (SND-UI-004): its start-up, or its following of the control plane, threw. The app
    /// logs the code and the exception's type, then ends rather than lingering without a window or tray.
    /// </summary>
    public const int FailedExitCode = 2;

    /// <summary>The app with its theme only: no window, nothing followed.</summary>
    public SindriApp()
    {
    }

    private SindriApp(ShellViewModel shell, Preferences preferences, SindriPlatform platform, TimeProvider clock)
    {
        Shell = shell;
        _preferences = preferences;
        _clock = clock;
        Platform = platform;
    }

    /// <summary>The app in the shell (UI spec §3.2, §15): the shell window over <paramref name="platform"/>'s adapters.</summary>
    /// <param name="platform">The head's adapters.</param>
    /// <param name="clock">The clock for every timing rule.</param>
    /// <returns>The app.</returns>
    public static SindriApp Create(SindriPlatform platform, TimeProvider clock)
    {
        // AppBuilder.Configure runs this factory before Avalonia installs its synchronization context, and the view models
        // capture the current one when they are built: install it first, or every timer callback would run on its own thread.
        Avalonia.Threading.AvaloniaSynchronizationContext.InstallIfNeeded();

        // One writer of the preferences for the whole app: the shell and Settings share it, so their writes queue.
        var preferences = new Preferences(platform.Preferences);
        // Copy, open-link and the pickers act on the top level the app shows in, which exists only once the app does.
        SindriApp? app = null;
        TopLevel? Top() => app?.TopLevel();
        var clipboard = new AvaloniaClipboard(Top);
        var launcher = EditorLauncher.OfProcess(new AvaloniaLauncher(Top));
#pragma warning disable CA2000 // the shell view model keeps the client for the app's process
        var api = new SindriApiClient(Loopback(), platform.Token, clock, platform.Log);
        var stopper = new HttpSessionStopper(Loopback(), platform.Token);   // the shell view model keeps the stopper's client too
#pragma warning restore CA2000
        var folders = new AvaloniaFolderPicker(Top);
        var files = new AvaloniaFilePicker(Top);
        app = new(new ShellViewModel(platform.Records, api, clock, preferences, clipboard, platform.Motion, new WindowPorts(launcher, files, folders, new WebSocketTerminalConnector(platform.Token), stopper) { EvolutionReport = platform.EvolutionReport, Starter = platform.Starter, Log = platform.Log, Web = platform.Web }), preferences, platform, clock);
        return app;
    }

    /// <summary>Stops reading the single instance's messages (the app's exit does; a test that starts the app calls it).</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _listening.Cancel();
            _listening.Dispose();
        }
    }

    /// <summary>The shell the app was built over; null for the theme-only app.</summary>
    internal ShellViewModel? Shell { get; }

    /// <summary>
    /// The top level the app shows in, which Copy, open-link and the pickers act on: the desktop's main window, or the top
    /// level that holds a single-view head's one view. Null while nothing is shown.
    /// </summary>
    /// <returns>The top level, or null.</returns>
    internal TopLevel? TopLevel() => ApplicationLifetime switch
    {
        IClassicDesktopStyleApplicationLifetime desktop => desktop.MainWindow,
        ISingleViewApplicationLifetime single => Avalonia.Controls.TopLevel.GetTopLevel(single.MainView),
        _ => null,
    };

    /// <summary>The head's adapters, or null for the theme-only app.</summary>
    internal SindriPlatform? Platform { get; }

    /// <summary>
    /// Ends the app with an exit code: the lifetime's Shutdown. A headless test replaces it, since the real one also shuts
    /// the UI thread's dispatcher down, which the test session shares.
    /// </summary>
    internal Action<IControlledApplicationLifetime, int> End { get; set; } = static (lifetime, exitCode) => lifetime.Shutdown(exitCode);

    // The API is on loopback: never through a configured proxy (as the CLI's client), and a connect that hangs fails in 2 s.
    // The client owns no timeout of its own, so the event stream stays open.
    private static HttpClient Loopback() =>
#pragma warning disable CA2000 // the client lives for the app's process
        new(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(2) }) { Timeout = Timeout.InfiniteTimeSpan };

#pragma warning restore CA2000
    /// <inheritdoc />
    public override void Initialize()
    {
        // Before the theme loads: the slide-in rows key-frame RenderTransform, which Avalonia 12 has no animator for (#2535).
        TransformKeyFrames.Register();
        AvaloniaXamlLoader.Load(this);
    }

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (Shell is not null && _preferences is not null && Platform is { } platform && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // A later launch is answered from now on, while the window is still being built (ShellOpened hands the
            // messages to the window's lifetime); reading ends when the head disposes the instance.
            _listener = new InstanceListener(platform.Instance, desktop.Args);
            _ = _listener.Listen(_listening.Token);
            WatchEarlyActivation(desktop);
            desktop.Exit += (_, _) => Dispose();
            if (OperatingSystem.IsMacOS())
            {
                AddWallMenu(Shell);
                AddMateMenu(Shell);
            }

            // Started on the UI thread, so the view models' awaits come back to it. Its failure is observed there: logged,
            // then the app ends with FailedExitCode.
            _ = Open(desktop, Shell, _preferences, platform).ContinueWith(
                opened => Fail(desktop, platform, opened.Exception),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.FromCurrentSynchronizationContext());
        }
        else if (Shell is not null && _preferences is not null && Platform is { } head && ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            // A head with one view (a phone): the same shell with no window, tray or second launch. It can't end itself, so a
            // failure is logged and then shown in the view's place.
            _ = Show(single, Shell, _preferences, head).ContinueWith(
                shown => Fail(single, head, shown.Exception),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.FromCurrentSynchronizationContext());
        }

        base.OnFrameworkInitializationCompleted();
    }

    // The window opens once the preferences are read (the text scale and reduced motion, applied before the first frame;
    // its bounds, the sheet width and the last page), then follows.
    private async Task Open(IClassicDesktopStyleApplicationLifetime desktop, ShellViewModel shell, Preferences preferences, SindriPlatform platform)
    {
        var settings = await Settings(shell, preferences, platform).ConfigureAwait(true);
        desktop.Exit += (_, _) => settings.Dispose();
        await shell.Restore(CancellationToken.None).ConfigureAwait(true);
        var window = new ShellWindow { DataContext = shell };
        window.SettingsSlot.Content = new SettingsView { DataContext = settings };
        SettingsTheme.Follow(window, settings);
        desktop.MainWindow = window;
        window.Show();
        ShellOpened(desktop, window, shell);
        WatchFirstTour(shell);
        await shell.Run(CancellationToken.None).ConfigureAwait(true);
    }

    // The one view of a single-view head: the shell view with Settings in its slot, then the shell follows.
    private async Task Show(ISingleViewApplicationLifetime single, ShellViewModel shell, Preferences preferences, SindriPlatform platform)
    {
        var settings = await Settings(shell, preferences, platform).ConfigureAwait(true);
        await shell.Restore(CancellationToken.None).ConfigureAwait(true);
        var view = new ShellView { DataContext = shell };
        view.SettingsSlot.Content = new SettingsView { DataContext = settings };
        SettingsTheme.Follow(view, settings);
        single.MainView = view;
        if (this.TryGetFeature<IActivatableLifetime>() is { } lifetime)
        {
            lifetime.Deactivated += (_, e) => Activation(view, e.Kind, away: true);
            lifetime.Activated += (_, e) => Activation(view, e.Kind, away: false);
        }
        await shell.Run(CancellationToken.None).ConfigureAwait(true);
    }

    // Only the background: a link or a file that opens the app says nothing about whether it was away.
    private static void Activation(Control view, ActivationKind kind, bool away)
    {
        if (kind == ActivationKind.Background)
        {
            AppFront.SetAway(view, away);
        }
    }

    private static void Fail(ISingleViewApplicationLifetime single, SindriPlatform platform, AggregateException? failure)
    {
        var cause = (failure?.InnerException ?? failure)?.GetType().Name ?? "unknown";
        StartFailedLog.Shown(platform.Log, cause);
        single.MainView = new StartFailedView(cause);
    }

    // The code and the exception's type only: its message and stack can carry paths and payloads.
    private void Fail(IClassicDesktopStyleApplicationLifetime desktop, SindriPlatform platform, AggregateException? failure)
    {
        var cause = failure?.InnerException ?? failure;
        SindriAppLog.Failed(platform.Log, cause?.GetType().Name ?? "unknown");
        End(desktop, FailedExitCode);
    }

    // Settings (⌘,) over the preferences and the OS setting, applying to this app's resources and the shell's lists. A preferences file that
    // can't be read leaves the theme's own values (the defaults) in place.
    private async Task<SettingsViewModel> Settings(ShellViewModel shell, Preferences preferences, SindriPlatform platform)
    {
        var theme = SettingsTheme.For(this);
        var settings = new SettingsViewModel(preferences, platform.Motion, appearance =>
        {
            theme(appearance);
            shell.ApplyAppearance(appearance); // the lists' caps follow the text scale (screens §4.1)
        }, shell.Setup, shell.Health.ModelChoice, new ViewModels.Sandbox.SandboxSettingsViewModel(shell.Health.Sandbox), new PickLines(shell.Health.LabelChoice, shell.Health.SurfaceChoice))
        {
            StandingInstructions = shell.StandingInstructions,
            Library = shell.LibraryRoots,
            LinearConnection = shell.LinearConnection,
            TodoNoteCard = shell.TodoNoteCard,
            RemoteAccess = shell.RemoteAccess,
            Banners = shell.Banners,
            StartTour = shell.OpenTour,
        };
        shell.SettingFilterRequested += (_, e) => settings.Filter = e.Value;   // a palette Settings entry (#3362)
        settings.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(SettingsViewModel.HomeAsRows), StringComparison.Ordinal))
            {
                _ = shell.ShowHomeAsRows(settings.HomeAsRows);   // Settings' switch changes Home at once (home spec §7.1, U1)
            }
        };
        try
        {
            await settings.Load(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The defaults stay; a later change in Settings tries the file again.
        }

        return settings;
    }

    // Offers the five-step tour once on a first run as soon as Sindri connects (#6111).
    private static void WatchFirstTour(ShellViewModel shell)
    {
        if (shell.Tour.HasSeen || shell.OfferFirstTour())
        {
            return;
        }

        void onState(object? sender, PropertyChangedEventArgs e)
        {
            if (string.Equals(e.PropertyName, nameof(ShellViewModel.State), StringComparison.Ordinal) && shell.State == ShellState.Normal)
            {
                shell.PropertyChanged -= onState;
                _ = shell.OfferFirstTour();
            }
        }

        shell.PropertyChanged += onState;
    }

    /// <summary>The platform wiring's hook: the shell window is shown and its view model about to follow.</summary>
    /// <param name="desktop">The desktop lifetime.</param>
    /// <param name="window">The shell window.</param>
    /// <param name="shell">Its view model (a deep link from the single instance navigates it).</param>
    partial void ShellOpened(IClassicDesktopStyleApplicationLifetime desktop, ShellWindow window, ShellViewModel shell);

    /// <summary>Subscribes to OS activation events before the async startup awaits so cold-launch macOS URLs are buffered.</summary>
    /// <param name="desktop">The desktop lifetime.</param>
    partial void WatchEarlyActivation(IClassicDesktopStyleApplicationLifetime desktop);
}
