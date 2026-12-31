using System.Runtime.InteropServices;

namespace Aw.Hooks.Infrastructure;

internal static partial class SafeRegularFile
{
    internal static int NonBlockNoFollowFlags(bool isMacOs, Architecture arch)
    {
        if (isMacOs)
        {
            return 0x0004 | 0x0100; // O_NONBLOCK | O_NOFOLLOW (Darwin)
        }

        // Linux: O_NONBLOCK = 0x0800; O_NOFOLLOW is 0x8000 on arm64 (0x10000 is O_DIRECT), 0x20000 on x86_64.
        var noFollow = arch == Architecture.Arm64 ? 0x8000 : 0x20000;
        return 0x0800 | noFollow;
    }

    private static bool TryAppendExistingUnix(string path, byte[] bytes)
    {
        var fd = PosixOpen(path, WriteAppendNoFollowFlags());
        if (fd < 0)
        {
            return false;
        }

        try
        {
            return PosixLseek(fd, 0, SeekCur) >= 0 && WriteAllUnix(fd, bytes);
        }
        finally
        {
            _ = PosixClose(fd);
        }
    }

    private static unsafe bool WriteAllUnix(int fd, byte[] bytes)
    {
        const int Eintr = 4;
        var offset = 0;
        fixed (byte* ptr = bytes)
        {
            while (offset < bytes.Length)
            {
                var written = PosixWrite(fd, ptr + offset, (nuint)(bytes.Length - offset));
                if (written > 0)
                {
                    offset += (int)written;
                    continue;
                }

                if (written < 0 && Marshal.GetLastPInvokeError() == Eintr)
                {
                    continue;
                }

                return false;
            }
        }

        return true;
    }

    private static int WriteAppendNoFollowFlags()
    {
        var baseFlags = NonBlockNoFollowFlags(OperatingSystem.IsMacOS(), RuntimeInformation.ProcessArchitecture);
        var writeAppend = OperatingSystem.IsMacOS() ? 0x0001 | 0x0008 : 0x0001 | 0x0400;
        return baseFlags | writeAppend;
    }

    private static int ReadOnlyNoFollowFlags() =>
        NonBlockNoFollowFlags(OperatingSystem.IsMacOS(), RuntimeInformation.ProcessArchitecture);

    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int PosixOpen(string path, int flags);

    [LibraryImport("libc", EntryPoint = "lseek")]
    private static partial long PosixLseek(int fd, long offset, int whence);

    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    private static unsafe partial nint PosixWrite(int fd, byte* buffer, nuint count);

    [LibraryImport("libc", EntryPoint = "close")]
    private static partial int PosixClose(int fd);
}
