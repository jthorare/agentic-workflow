using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Ui.Platform;

/// <summary>The platform adapters a head hands the app (one per port), so a new port doesn't change <see cref="Views.SindriApp.Create(SindriPlatform, TimeProvider)"/>'s signature.</summary>
/// <param name="Records">Where the control plane recorded its endpoint.</param>
/// <param name="Token">The control plane's per-start human token, read at each call and sent as X-Sindri-Token.</param>
/// <param name="Preferences">The local preferences.</param>
/// <param name="Motion">The OS reduce-motion setting.</param>
/// <param name="Instance">The single-instance claim and its messages.</param>
/// <param name="Tray">The tray icon.</param>
public sealed record SindriPlatform(
    IEndpointRecordSource Records,
    IHumanTokenSource Token,
    IPreferencesStore Preferences,
    IMotionPreference Motion,
    ISingleInstance Instance,
    ITray Tray)
{
    /// <summary>The local Evolution report the desktop can open.</summary>
    public string? EvolutionReport { get; init; }

    /// <summary>The app's log (the desktop head's writes JSON lines on standard error through Aw.Kernel.Telemetry); none by default.</summary>
    public ILogger Log { get; init; } = NullLogger.Instance;

    /// <summary>Starts the installed 'sindri' when the app finds it down (first-run spec decision 2a); none by default, and the Not running card then only names the command.</summary>
    public ISindriStarter? Starter { get; init; }

    /// <summary>Shows a page of an app on this computer in the Workshop; none by default, and then the page says that this app can't.</summary>
    public IWebEngine? Web { get; init; }

    /// <summary>Writes one line about a freeze of the screen's thread; none by default, and then nothing watches for one.</summary>
    public Action<string>? FreezeLine { get; init; }

    /// <summary>The dock or taskbar badge (U3'); a platform without one keeps the <see cref="NullDockBadge"/>.</summary>
    public IDockBadge DockBadge { get; init; } = new NullDockBadge();
}
