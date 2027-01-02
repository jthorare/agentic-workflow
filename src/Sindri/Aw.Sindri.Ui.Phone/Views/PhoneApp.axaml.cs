using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Styling;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Intents;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The phone app. A head makes it over its ports and tells it when the app leaves the screen and comes back; the constructor without ports is the theme only.</summary>
public sealed class PhoneApp : Application
{
    private readonly PhonePorts? _ports;
    private PhoneViewModel? _phone;

    internal PhoneIntentHost? Intents { get; init; }

    private bool _contrast;

    /// <summary>Gets what notifications do, or null in an app without ports. It shares Siri's saved computers: a second copy would write over the first.</summary>
    internal NoticeHost? Notices => field ??= _ports is null ? null : new NoticeHost(_ports, Intents?.Book);

    /// <summary>The theme only: for the XAML loader and the headless tests.</summary>
    public PhoneApp()
    {
    }

    /// <summary>The app.</summary>
    /// <param name="ports">The head's ports.</param>
    public PhoneApp(PhonePorts ports)
    {
        _ports = ports;
    }

    /// <inheritdoc />
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        CoastGuard.Watch();
        SpokenMarks.Watch();
    }

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (_ports is not null && ApplicationLifetime is ISingleViewApplicationLifetime lifetime)
        {
            // The view models take the current context when they are built, and the link reports on its own threads.
            AvaloniaSynchronizationContext.InstallIfNeeded();
            _phone = new PhoneViewModel(_ports, PhoneTabs.All, Intents?.Book ?? Notices?.Book);
            lifetime.MainView = new PhoneView { DataContext = _phone };
            _ = Follow(_ports.System);
            Notices?.Attach(_phone);
            Intents?.Attach(_phone);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>On the UI thread, open a saved computer's tab after unlock. The sender supplies a single-use nonce and a deadline within five minutes.</summary>
    internal Task Navigate(string computerId, string destination, DateTimeOffset expiresAt, Guid nonce) =>
        _phone is not null && PendingNavigation.Parse(computerId, destination, expiresAt, nonce) is { } target
            ? _phone.Navigate(target)
            : Task.CompletedTask;

    /// <summary>The app went to the background. Call it there and not when it only lost the focus: the phone's own owner check takes the focus too.</summary>
    /// <returns>Ends when nothing secret is held any more.</returns>
    public Task Leave() => _phone?.Leave() ?? Task.CompletedTask;

    /// <summary>The app is in front of a person: call it each time that it becomes active. Only the first time does anything.</summary>
    public void Launched() => _phone?.Launched();

    /// <summary>The app is on the screen again.</summary>
    /// <returns>Ends when the link was told.</returns>
    public Task Return() => _phone?.Return() ?? Task.CompletedTask;

    /// <summary>Takes the phone's Increase Contrast and Reduce Motion, now and each time one of them changes.</summary>
    /// <param name="system">The phone.</param>
    /// <returns>Stops following.</returns>
    internal Action Follow(IPhoneSystem system)
    {
        void Changed(object? sender, EventArgs e) => Show(system);
        system.LookChanged += Changed;
        Show(system);
        return () => system.LookChanged -= Changed;
    }

    private void Show(IPhoneSystem system)
    {
        Resources["Phone.LessMotion"] = system.LessMotion;
        if (system.MoreContrast == _contrast)
        {
            return;
        }

        // why: the light look already has a dictionary of its own, so the stronger colours go over it; the dark one is the tokens themselves
        _contrast = system.MoreContrast;
        var looks = Resources.ThemeDictionaries;
        var light = (ResourceDictionary)looks[ThemeVariant.Light];
        var stronger = (ResourceDictionary)Resources["Contrast.Light"]!;   // why: declared in PhoneApp.axaml
        if (_contrast)
        {
            light.MergedDictionaries.Add(stronger);
            looks[ThemeVariant.Dark] = (ResourceDictionary)Resources["Contrast.Dark"]!;   // why: declared in PhoneApp.axaml
        }
        else
        {
            _ = light.MergedDictionaries.Remove(stronger);
            _ = looks.Remove(ThemeVariant.Dark);
        }
    }

    /// <summary>Gets the colour behind every screen, for what a head draws itself.</summary>
    internal Color Canvas => TryGetResource("Color.Canvas", ActualThemeVariant, out var found) && found is Color color ? color : Colors.Black;

    /// <summary>Asks for a frame of what the app shows now.</summary>
    /// <returns>Ends when that frame has been drawn. It fails when there is no view to draw.</returns>
    internal Task Drawn() => ApplicationLifetime is ISingleViewApplicationLifetime { MainView: { } view } ? Drawn(view) : NotShown();

    /// <summary>Asks for a frame of the window that holds the view.</summary>
    /// <param name="view">The view.</param>
    /// <returns>Ends when that frame has been drawn. It fails when the view is in no window.</returns>
    internal static Task Drawn(Visual view) => ElementComposition.GetElementVisual(view) is { } visual ? visual.Compositor.RequestCompositionBatchCommitAsync().Rendered : NotShown();

    private static Task NotShown() => Task.FromException(new InvalidOperationException("the app has no view on a screen"));

    /// <summary>Sizes the text for the phone's setting.</summary>
    /// <param name="scale">1 for the default.</param>
    public void ScaleText(double scale) => PhoneTextScale.Apply(Resources, scale);
}
