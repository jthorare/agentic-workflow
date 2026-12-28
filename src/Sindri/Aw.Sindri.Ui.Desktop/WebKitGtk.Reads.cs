using System.Runtime.InteropServices;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>The calls that read a page (<see cref="WebKitGtk"/>, continued; issue 7048): a script in a world of its own, and WebKit's own picture of the page.</summary>
internal static partial class WebKitGtk
{
    private const string Cairo = "libcairo.so.2";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void Ready(nint source, nint result, nint data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int Written(nint data, nint bytes, uint length);

    [LibraryImport(Library, EntryPoint = "webkit_web_view_evaluate_javascript", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void Evaluate(nint page, string script, nint length, string world, nint source, nint cancellable, Ready ready, nint data);

    [LibraryImport(Library, EntryPoint = "webkit_web_view_evaluate_javascript_finish")]
    internal static partial nint Evaluated(nint page, nint result, nint error);

    [LibraryImport(Library, EntryPoint = "jsc_value_is_string")]
    internal static partial int IsText(nint value);

    [LibraryImport(Library, EntryPoint = "jsc_value_to_string")]
    internal static partial nint Text(nint value);

    [LibraryImport(Library, EntryPoint = "webkit_web_view_get_snapshot")]
    internal static partial void Snapshot(nint page, int region, int options, nint cancellable, Ready ready, nint data);

    [LibraryImport(Library, EntryPoint = "webkit_web_view_get_snapshot_finish")]
    internal static partial nint Snapped(nint page, nint result, nint error);

    [LibraryImport(GObject, EntryPoint = "g_object_unref")]
    internal static partial void Release(nint value);

    [LibraryImport("libglib-2.0.so.0", EntryPoint = "g_free")]
    internal static partial void Free(nint text);

    [LibraryImport(Cairo, EntryPoint = "cairo_image_surface_get_format")]
    internal static partial int Format(nint picture);

    [LibraryImport(Cairo, EntryPoint = "cairo_image_surface_get_width")]
    internal static partial int Width(nint picture);

    [LibraryImport(Cairo, EntryPoint = "cairo_image_surface_get_height")]
    internal static partial int Height(nint picture);

    [LibraryImport(Cairo, EntryPoint = "cairo_image_surface_get_stride")]
    internal static partial int Stride(nint picture);

    [LibraryImport(Cairo, EntryPoint = "cairo_image_surface_get_data")]
    internal static partial nint Pixels(nint picture);

    [LibraryImport(Cairo, EntryPoint = "cairo_surface_write_to_png_stream")]
    internal static partial int WritePng(nint picture, Written write, nint data);

    [LibraryImport(Cairo, EntryPoint = "cairo_surface_destroy")]
    internal static partial void ReleasePicture(nint picture);
}
