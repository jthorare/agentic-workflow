using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Captures a non-blank bitmap snapshot of a macOS WKWebView (NSView) through the Objective-C runtime (issue 7048, row 126).
/// Uses AOT-safe [LibraryImport] calls to libobjc.A.dylib and fails closed returning null when the view is absent, empty, or blank.
/// </summary>
/// <param name="view">Native WKWebView* (NSView*) handle.</param>
[SupportedOSPlatform("macos")]
internal sealed partial class MacPageReads(nint view)
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";

    private static readonly nint _selBounds = RegisterName("bounds");
    private static readonly nint _selBitmapRep = RegisterName("bitmapImageRepForCachingDisplayInRect:");
    private static readonly nint _selCacheDisplay = RegisterName("cacheDisplayInRect:toBitmapImageRep:");
    private static readonly nint _selPixelsWide = RegisterName("pixelsWide");
    private static readonly nint _selPixelsHigh = RegisterName("pixelsHigh");
    private static readonly nint _selBytesPerRow = RegisterName("bytesPerRow");
    private static readonly nint _selSamplesPerPixel = RegisterName("samplesPerPixel");
    private static readonly nint _selBitsPerPixel = RegisterName("bitsPerPixel");
    private static readonly nint _selBitmapFormat = RegisterName("bitmapFormat");
    private static readonly nint _selBitmapData = RegisterName("bitmapData");

    /// <summary>Captures what shows in the WKWebView and encodes a marked PNG off the UI thread.</summary>
    /// <param name="marked">Where the marked part stands on the page.</param>
    /// <param name="cancellationToken">Cancels PNG encoding.</param>
    /// <returns>The picture, or null when capture fails or yields a blank image.</returns>
    internal Task<PagePicture?> Picture(PartBox marked, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS() || view == 0 || cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult<PagePicture?>(null);
        }

        if (CaptureRaw() is not { } raw)
        {
            return Task.FromResult<PagePicture?>(null);
        }

        return Task.Run(
            () => MacBitmapPixels.ToPicture(raw.Bytes, raw.Layout, marked),
            cancellationToken);
    }

    private CapturedBitmap? CaptureRaw()
    {
        _ = NativeLibrary.TryLoad(AppKit, out _);
        var pool = AutoreleasePoolPush();
        try
        {
            var bounds = GetBounds(view);
            if (!double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height) || bounds.Width <= 0 || bounds.Height <= 0)
            {
                return null;
            }

            var rep = SendPointerRect(view, _selBitmapRep, bounds);
            if (rep == 0)
            {
                return null;
            }

            SendVoidRectPointer(view, _selCacheDisplay, bounds, rep);
            return CopyBitmap(rep);
        }
        finally
        {
            AutoreleasePoolPop(pool);
        }
    }

    private static CapturedBitmap? CopyBitmap(nint rep)
    {
        var width = SendNint(rep, _selPixelsWide);
        var height = SendNint(rep, _selPixelsHigh);
        var bytesPerRow = SendNint(rep, _selBytesPerRow);
        var samplesPerPixel = SendNint(rep, _selSamplesPerPixel);
        var bitsPerPixel = SendNint(rep, _selBitsPerPixel);
        var bitmapFormat = SendNuint(rep, _selBitmapFormat);
        var dataPtr = SendNint(rep, _selBitmapData);
        if (dataPtr == 0 || width <= 0 || height <= 0 || width > MacBitmapPixels.MaxDimension || height > MacBitmapPixels.MaxDimension)
        {
            return null;
        }

        var totalBytes = (long)bytesPerRow * height;
        if (bytesPerRow < (long)width * MacBitmapPixels.PixelBytes || totalBytes <= 0 || totalBytes > int.MaxValue)
        {
            return null;
        }

        var buffer = new byte[(int)totalBytes];
        Marshal.Copy(dataPtr, buffer, 0, buffer.Length);
        return new CapturedBitmap(buffer, new MacBitmapLayout((int)width, (int)height, (int)bytesPerRow, (int)samplesPerPixel, (int)bitsPerPixel, bitmapFormat));
    }

    private static CGRect GetBounds(nint target)
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            SendRectStret(out var rect, target, _selBounds);
            return rect;
        }

        return SendRect(target, _selBounds);
    }

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPush")]
    private static partial nint AutoreleasePoolPush();

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPop")]
    private static partial void AutoreleasePoolPop(nint pool);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint RegisterName(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial CGRect SendRect(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend_stret")]
    private static partial void SendRectStret(out CGRect result, nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendPointerRect(nint receiver, nint selector, CGRect rect);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendVoidRectPointer(nint receiver, nint selector, CGRect rect, nint arg);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendNint(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nuint SendNuint(nint receiver, nint selector);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct CGRect
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Width;
        public readonly double Height;
    }

    private sealed record CapturedBitmap(byte[] Bytes, MacBitmapLayout Layout);
}
