using System.Reflection;
using System.Runtime.InteropServices;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>The few calls of WebKitGTK and GObject that Avalonia's web view has no safe way to make. Each runs on <see cref="GtkThread"/>.</summary>
internal static partial class WebKitGtk
{
    /// <summary>The GTK library.</summary>
    internal const string Gtk = "libgtk-3.so.0";

    private const string Library = "webkit2gtk";
    private const string GObject = "libgobject-2.0.so.0";

    static WebKitGtk()
    {
        NativeLibrary.SetDllImportResolver(typeof(WebKitGtk).Assembly, Resolve);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void LoadChanged(nint page, int step, nint data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int LoadFailed(nint page, int step, nint address, nint error, nint data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void Destroyed(nint data, nint closure);

    /// <summary>The engine's library names, in the order Avalonia's web view tries them: both must load the same one.</summary>
    internal static string[] Names { get; } = ["libwebkit2gtk-4.1.so.0", "libwebkit2gtk-4.0.so.37"];

    [LibraryImport(Library, EntryPoint = "webkit_web_view_get_uri")]
    internal static partial nint Address(nint page);

    [LibraryImport(Library, EntryPoint = "webkit_web_view_can_go_back")]
    internal static partial int CanGoBack(nint page);

    [LibraryImport(Library, EntryPoint = "webkit_web_view_can_go_forward")]
    internal static partial int CanGoForward(nint page);

    [LibraryImport(Library, EntryPoint = "webkit_web_view_go_back")]
    internal static partial void GoBack(nint page);

    [LibraryImport(Library, EntryPoint = "webkit_web_view_go_forward")]
    internal static partial void GoForward(nint page);

    [LibraryImport(GObject, EntryPoint = "g_signal_connect_data", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nuint Connect(nint page, string signal, LoadChanged handler, nint data, Destroyed destroyed, int flags);

    [LibraryImport(GObject, EntryPoint = "g_signal_connect_data", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nuint Connect(nint page, string signal, LoadFailed handler, nint data, Destroyed destroyed, int flags);

    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (!string.Equals(name, Library, StringComparison.Ordinal))
        {
            return 0;   // as usual
        }

        foreach (var library in Names)
        {
            if (NativeLibrary.TryLoad(library, out var handle))
            {
                return handle;
            }
        }

        return 0;
    }
}
