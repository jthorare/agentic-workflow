using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>Native macOS Objective-C, Block ABI, and CoreGraphics P/Invoke declarations for <see cref="MacPageReads"/>.</summary>
internal sealed partial class MacPageReads
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string WebKit = "/System/Library/Frameworks/WebKit.framework/WebKit";

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPush")]
    private static partial nint AutoreleasePoolPush();

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPop")]
    private static partial void AutoreleasePoolPop(nint pool);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint RegisterName(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendTakeSnapshot(nint receiver, nint selector, nint configuration, nint completionBlock);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendCgImage(nint receiver, nint selector, nint proposedRect, nint context, nint hints);

    [LibraryImport(CoreGraphics, EntryPoint = "CGImageGetWidth")]
    private static partial nuint CGImageGetWidth(nint image);

    [LibraryImport(CoreGraphics, EntryPoint = "CGImageGetHeight")]
    private static partial nuint CGImageGetHeight(nint image);

    [LibraryImport(CoreGraphics, EntryPoint = "CGColorSpaceCreateDeviceRGB")]
    private static partial nint CGColorSpaceCreateDeviceRGB();

    [LibraryImport(CoreGraphics, EntryPoint = "CGColorSpaceRelease")]
    private static partial void CGColorSpaceRelease(nint colorSpace);

#pragma warning disable AW1006 // why: CoreGraphics C ABI CGBitmapContextCreate requires 7 parameters
    [LibraryImport(CoreGraphics, EntryPoint = "CGBitmapContextCreate")]
    private static partial nint CGBitmapContextCreate(nint data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, nint space, uint bitmapInfo);
#pragma warning restore AW1006

    [LibraryImport(CoreGraphics, EntryPoint = "CGContextDrawImage")]
    private static partial void CGContextDrawImage(nint context, CGRect rect, nint image);

    [LibraryImport(CoreGraphics, EntryPoint = "CGContextRelease")]
    private static partial void CGContextRelease(nint context);

    // Deferred macOS-only native lookups: never loaded unless OperatingSystem.IsMacOS() holds and capture is invoked.
    [SupportedOSPlatform("macos")]
    private static unsafe class MacNative
    {
        internal static readonly nint StackBlockIsa = ResolveStackBlockIsa();
        internal static readonly nint SelTakeSnapshot = RegisterName("takeSnapshotWithConfiguration:completionHandler:");
        internal static readonly nint SelCgImage = RegisterName("CGImageForProposedRect:context:hints:");
        internal static readonly nint Descriptor = AllocateDescriptor();

        private static nint ResolveStackBlockIsa()
        {
            _ = NativeLibrary.TryLoad(AppKit, out _);
            _ = NativeLibrary.TryLoad(WebKit, out _);
            _ = NativeLibrary.TryLoad(CoreGraphics, out _);
            return NativeLibrary.TryLoad(LibSystem, out var sys) && NativeLibrary.TryGetExport(sys, "_NSConcreteStackBlock", out var sym) ? sym : 0;
        }

        private static nint AllocateDescriptor()
        {
            var desc = (BlockDescriptor*)NativeMemory.AllocZeroed((nuint)sizeof(BlockDescriptor));
            desc->Reserved = 0;
            desc->Size = (nuint)sizeof(SnapshotBlock);
            desc->CopyHelper = &CopyBlock;
            desc->DisposeHelper = &DisposeBlock;
            return (nint)desc;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct CGRect(double x, double y, double width, double height)
    {
        public readonly double X = x;
        public readonly double Y = y;
        public readonly double Width = width;
        public readonly double Height = height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct BlockDescriptor
    {
        public nuint Reserved;
        public nuint Size;
        public delegate* unmanaged[Cdecl]<nint, nint, void> CopyHelper;
        public delegate* unmanaged[Cdecl]<nint, void> DisposeHelper;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct SnapshotBlock
    {
        public nint Isa;
        public int Flags;
        public int Reserved;
        public delegate* unmanaged[Cdecl]<nint, nint, nint, void> Invoke;
        public nint Descriptor;
        public nint StateHandle;
    }
}
