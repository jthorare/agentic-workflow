using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>A folder held open: what is deleted through it is deleted relative to the opened folder. No level is opened through a link.</summary>
internal sealed partial class OpenedFolder : SafeHandleMinusOneIsInvalid
{
    private const string Library = "libc";

    // why: a "libc" resolver is per assembly, and Aw.Kernel.Platform's covers only its own calls, so this assembly sets its own
    static OpenedFolder()
    {
        NativeLibrary.SetDllImportResolver(typeof(OpenedFolder).Assembly, ResolveLibc);
    }

    private static IntPtr ResolveLibc(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(name, Library, StringComparison.Ordinal))
        {
            return IntPtr.Zero;
        }

        return OperatingSystem.IsMacOS() ? NativeLibrary.Load("/usr/lib/libSystem.dylib")
            : OperatingSystem.IsLinux() ? NativeLibrary.Load("libc.so.6")
            : IntPtr.Zero;
    }

    public OpenedFolder()
        : base(ownsHandle: true)
    {
    }

    private static bool Supported => OperatingSystem.IsMacOS() || OperatingSystem.IsLinux();

    // why: the flag values differ per OS, and on Linux per processor
    private static int OpenFlags => OperatingSystem.IsMacOS() ? 0x100000 | 0x100 | 0x1000000
        : RuntimeInformation.ProcessArchitecture is Architecture.Arm or Architecture.Arm64 ? 0x4000 | 0x8000 | 0x80000
        : 0x10000 | 0x20000 | 0x80000;

    private static int CurrentDirectory => OperatingSystem.IsMacOS() ? -2 : -100;

    private static int RemoveDirectoryFlag => OperatingSystem.IsMacOS() ? 0x80 : 0x200;

    /// <summary>Opens a folder by its full path; the folder itself may not be a link.</summary>
    /// <param name="path">The folder.</param>
    /// <returns>The folder, or null when it is not there, is a link or this OS has no such call.</returns>
    internal static OpenedFolder? Open(string path) => Supported ? Checked(OpenAt(CurrentDirectory, path, OpenFlags)) : null;

    /// <summary>Opens a folder in this one.</summary>
    /// <param name="name">Its name, without a separator.</param>
    /// <returns>The folder, or null when it is not there or is a link.</returns>
    internal OpenedFolder? Child(string name) => Checked(OpenAt(this, name, OpenFlags));

    /// <summary>Removes a file or a link in this folder.</summary>
    /// <param name="name">Its name, without a separator.</param>
    /// <returns>0, or the errno.</returns>
    internal int DeleteFile(string name) => UnlinkAt(this, name, 0) == 0 ? 0 : Marshal.GetLastPInvokeError();

    /// <summary>Removes an empty folder in this one.</summary>
    /// <param name="name">Its name, without a separator.</param>
    /// <returns>0, or the errno.</returns>
    internal int DeleteFolder(string name) => UnlinkAt(this, name, RemoveDirectoryFlag) == 0 ? 0 : Marshal.GetLastPInvokeError();

    /// <inheritdoc />
    protected override bool ReleaseHandle() => Close(handle) == 0;

    private static OpenedFolder? Checked(OpenedFolder folder)
    {
        if (!folder.IsInvalid)
        {
            return folder;
        }

        folder.Dispose();
        return null;
    }

    [LibraryImport(Library, EntryPoint = "openat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial OpenedFolder OpenAt(int directory, string path, int flags);

    [LibraryImport(Library, EntryPoint = "openat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial OpenedFolder OpenAt(OpenedFolder directory, string path, int flags);

    [LibraryImport(Library, EntryPoint = "unlinkat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int UnlinkAt(OpenedFolder directory, string path, int flags);

    [LibraryImport(Library, EntryPoint = "close")]
    private static partial int Close(nint descriptor);
}
