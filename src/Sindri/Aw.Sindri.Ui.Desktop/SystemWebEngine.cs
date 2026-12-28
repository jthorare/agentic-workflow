using System.Runtime.InteropServices;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// The system's web engine through Avalonia.Controls.WebView (issue 7046): WebKitGTK on Linux, the system's own web view on macOS and
/// Windows. Nothing of it loads before the Workshop asks.
/// </summary>
/// <param name="isInstalled">Whether the engine's library is on this computer.</param>
internal sealed class SystemWebEngine(Func<bool> isInstalled) : IWebEngine
{
    /// <summary>What to install on Linux.</summary>
    internal const string Install = "Install WebKitGTK, then open the Workshop again. On Ubuntu and Debian the package is libwebkit2gtk-4.1-0, on Fedora it is webkit2gtk4.1.";

    private bool _found;

    /// <inheritdoc />
    /// <remarks>Asked again until it is there, so an install needs no restart of the app.</remarks>
    public string? Missing => (_found = _found || isInstalled()) ? null : Install;

    /// <summary>Looks for the engine's library: on Linux WebKitGTK and GTK 3; elsewhere it is part of the system.</summary>
    /// <returns>Whether it is there.</returns>
    internal static bool IsInstalled() => !OperatingSystem.IsLinux() || (Array.Exists(WebKitGtk.Names, Loads) && Loads(WebKitGtk.Gtk));

    /// <inheritdoc />
    public IWebPage Open(Func<Uri, bool> mayOpen) => new SystemWebPage(mayOpen);

    private static bool Loads(string library)
    {
        if (!NativeLibrary.TryLoad(library, out var handle))
        {
            return false;
        }

        NativeLibrary.Free(handle);
        return true;
    }
}
