using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Aw.Sindri.Infrastructure.Locks;

/// <summary>Which folder a path names, from stat(2): two spellings of one folder (letter case, the form of an accent, a link, a macOS firmlink) have the same device and inode.</summary>
internal static partial class Libc
{
    private const int StatBytes = 256;   // struct stat is 144 bytes on macOS and x64 Linux, 128 on arm64 Linux

    /// <summary>The device and inode of <paramref name="path"/>, links followed.</summary>
    /// <param name="path">An absolute path.</param>
    /// <param name="gone">True when the path names nothing (no such file, or a part of it is no folder).</param>
    /// <returns>The pair, or null when stat fails or this C library has no 'stat' to call (glibc before 2.33): then two folders can't be compared.</returns>
    internal static (int Device, ulong Inode)? Identity(string path, out bool gone)
    {
        gone = false;
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
        {
            return null;
        }

        var buffer = new byte[StatBytes];
        int done;
        try
        {
            // why: on x64 macOS plain 'stat' is the old layout with a 32-bit inode
            done = OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.X64 ? StatInode64(path, ref buffer[0]) : Stat(path, ref buffer[0]);
        }
        catch (EntryPointNotFoundException)
        {
            return null;   // boundary: an old C library
        }

        gone = done != 0 && Marshal.GetLastPInvokeError() is NoSuchFile or NotADirectory;

        // the device is at offset 0 and the inode at offset 8 on both systems (Linux's device is wider; its low half is enough to tell volumes apart)
        return done == 0 ? (BinaryPrimitives.ReadInt32LittleEndian(buffer), BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(8))) : null;
    }

    [LibraryImport(Library, EntryPoint = "stat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Stat(string path, ref byte buffer);

    [LibraryImport(Library, EntryPoint = "stat$INODE64", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int StatInode64(string path, ref byte buffer);
}
