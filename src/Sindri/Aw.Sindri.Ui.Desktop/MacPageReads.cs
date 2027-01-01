using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Captures a non-blank bitmap snapshot of an out-of-process macOS WKWebView via
/// 'takeSnapshotWithConfiguration:completionHandler:' and CoreGraphics BGRA8 rendering (issue 7048, row 126).
/// Uses AOT-safe [LibraryImport] and [UnmanagedCallersOnly] Objective-C block callbacks with deferred native lookups
/// so referencing this type on non-macOS platforms never triggers native loader errors.
/// </summary>
/// <param name="view">Native WKWebView* handle.</param>
[SupportedOSPlatform("macos")]
internal sealed partial class MacPageReads(nint view)
{
    private const int BlockHasCopyDispose = 1 << 25;
    private const uint Bgra32Little = 2u | (2u << 12); // kCGImageAlphaPremultipliedFirst | kCGImageByteOrder32Little

    /// <summary>Captures what shows in the WKWebView and encodes a marked PNG off the UI thread.</summary>
    /// <param name="marked">Where the marked part stands on the page.</param>
    /// <param name="cancellationToken">Cancels waiting or PNG encoding.</param>
    /// <returns>The picture, or null when capture fails or yields a blank image.</returns>
    internal async Task<PagePicture?> Picture(PartBox marked, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS() || view == 0 || cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        var captured = await TakeSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (captured is null)
        {
            return null;
        }

        return await Task.Run(() => PagePicture.Of(captured.BgraPixels, captured.Width, marked), cancellationToken).ConfigureAwait(false);
    }

    private async Task<CapturedImage?> TakeSnapshotAsync(CancellationToken cancellationToken) =>
        await BeginSnapshot().WaitAsync(cancellationToken).ConfigureAwait(false);

    private unsafe Task<CapturedImage?> BeginSnapshot()
    {
        if (MacNative.StackBlockIsa == 0 || MacNative.SelTakeSnapshot == 0 || MacNative.Descriptor == 0)
        {
            return Task.FromResult<CapturedImage?>(null);
        }

        var state = new SnapshotState();
        var block = new SnapshotBlock
        {
            Isa = MacNative.StackBlockIsa,
            Flags = BlockHasCopyDispose,
            Reserved = 0,
            Invoke = &OnSnapshotCompleted,
            Descriptor = MacNative.Descriptor,
            StateHandle = state.HandlePtr,
        };

        var pool = AutoreleasePoolPush();
        try
        {
            SendTakeSnapshot(view, MacNative.SelTakeSnapshot, configuration: 0, (nint)(&block));
        }
        finally
        {
            AutoreleasePoolPop(pool);
            state.Release();
        }

        return state.Task;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void CopyBlock(nint dst, nint src)
    {
        var ptr = ((SnapshotBlock*)src)->StateHandle;
        if (ptr != 0 && GCHandle.FromIntPtr(ptr).Target is SnapshotState state)
        {
            state.AddRef();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void DisposeBlock(nint block)
    {
        var ptr = ((SnapshotBlock*)block)->StateHandle;
        if (ptr != 0 && GCHandle.FromIntPtr(ptr).Target is SnapshotState state)
        {
            state.Release();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnSnapshotCompleted(nint block, nint nsImage, nint nsError)
    {
        var ptr = ((SnapshotBlock*)block)->StateHandle;
        if (ptr == 0 || GCHandle.FromIntPtr(ptr).Target is not SnapshotState state)
        {
            return;
        }

        try
        {
            state.Complete(RenderNsImage(nsImage, nsError));
        }
#pragma warning disable CA1031 // why: unmanaged Obj-C callback boundary must never throw across native frames
        catch (Exception)
#pragma warning restore CA1031
        {
            state.Complete(image: null);
        }
    }

    private static CapturedImage? RenderNsImage(nint nsImage, nint nsError)
    {
        if (nsError != 0 || nsImage == 0)
        {
            return null;
        }

        var cgImage = SendCgImage(nsImage, MacNative.SelCgImage, proposedRect: 0, context: 0, hints: 0);
        if (cgImage == 0)
        {
            return null;
        }

        var width = CGImageGetWidth(cgImage);
        var height = CGImageGetHeight(cgImage);
        return TryAllocBgra(width, height) is { } pixels && DrawBgra(cgImage, (int)width, (int)height, pixels)
            ? new CapturedImage(pixels, (int)width)
            : null;
    }

    private static byte[]? TryAllocBgra(nuint width, nuint height)
    {
        if (width is 0 or > MacBitmapPixels.MaxDimension || height is 0 or > MacBitmapPixels.MaxDimension)
        {
            return null;
        }

        var totalBytes = (long)width * (long)height * MacBitmapPixels.PixelBytes;
        return totalBytes is <= 0 or > int.MaxValue ? null : new byte[(int)totalBytes];
    }

    private static unsafe bool DrawBgra(nint cgImage, int width, int height, byte[] pixels)
    {
        var colorSpace = CGColorSpaceCreateDeviceRGB();
        if (colorSpace == 0)
        {
            return false;
        }

        try
        {
            fixed (byte* ptr = pixels)
            {
                var ctx = CGBitmapContextCreate((nint)ptr, (nuint)width, (nuint)height, 8, (nuint)(width * MacBitmapPixels.PixelBytes), colorSpace, Bgra32Little);
                if (ctx == 0)
                {
                    return false;
                }

                try
                {
                    CGContextDrawImage(ctx, new CGRect(0, 0, width, height), cgImage);
                    return true;
                }
                finally
                {
                    CGContextRelease(ctx);
                }
            }
        }
        finally
        {
            CGColorSpaceRelease(colorSpace);
        }
    }

    private sealed class SnapshotState
    {
        private readonly TaskCompletionSource<CapturedImage?> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private GCHandle _handle;
        private int _refs = 1;

        internal SnapshotState()
        {
            _handle = GCHandle.Alloc(this);
        }

        internal nint HandlePtr => GCHandle.ToIntPtr(_handle);

        internal Task<CapturedImage?> Task => _tcs.Task;

        internal void AddRef() => _ = Interlocked.Increment(ref _refs);

        internal void Complete(CapturedImage? image) => _ = _tcs.TrySetResult(image);

        internal void Release()
        {
            if (Interlocked.Decrement(ref _refs) == 0)
            {
                _ = _tcs.TrySetResult(null);
                if (_handle.IsAllocated)
                {
                    _handle.Free();
                }
            }
        }
    }

    private sealed record CapturedImage(byte[] BgraPixels, int Width);
}
