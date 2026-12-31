using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Aw.Hooks.Infrastructure;

internal static partial class SafeRegularFile
{
    [LibraryImport("libc", EntryPoint = "flock")]
    private static partial int Flock(int fd, int operation);

    internal static IDisposable? Lock(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            try { return IsSymlink(path) ? null : File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { return null; }
        }
        var fd = PosixOpen(path, ReadOnlyNoFollowFlags() | (OperatingSystem.IsMacOS() ? 0x1000000 : 0x80000));
        if (fd < 0)
        {
            return null;
        }

        if ((Directory.Exists(path) || PosixLseek(fd, 0, SeekCur) >= 0) && Flock(fd, 2 | 4) == 0)
        {
            return new SafeFileHandle(fd, ownsHandle: true);
        }

        _ = PosixClose(fd);
        return null;
    }

    internal static string? ReadText(string path)
    {
        try
        {
            using var handle = OpenRead(path);
            if (handle == null)
            {
                return null;
            }

            using var stream = new FileStream(handle, FileAccess.Read);
            if (stream.Length > 16 * 1024 * 1024)
            {
                return null;
            }

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static SafeFileHandle? OpenRead(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return IsSymlink(path) ? null : File.OpenHandle(path);
        }

        var fd = PosixOpen(path, ReadOnlyNoFollowFlags());
        if (fd < 0)
        {
            return null;
        }

        if (PosixLseek(fd, 0, SeekCur) >= 0)
        {
            return new SafeFileHandle(fd, ownsHandle: true);
        }
        _ = PosixClose(fd);
        return null;
    }
}
