using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Aw.Hooks.Infrastructure;

/// <summary>
/// Atomic, symlink- and FIFO-refusing regular file I/O with '0700' directories and '0600' files.
/// Uses 2-arg POSIX 'open(O_NOFOLLOW | O_NONBLOCK)' + 'lseek(..., SEEK_CUR)' so named pipes never block
/// and symlinks are never followed, while avoiding variadic 'open' ABI pitfalls on Apple Silicon.
/// </summary>
internal static partial class SafeRegularFile
{
    private const UnixFileMode DirMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode FileMode0600 = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const int SeekCur = 1;

    internal static bool EnsureOwnerDirectory(string directoryPath)
    {
        try
        {
            if (IsSymlink(directoryPath) || File.Exists(directoryPath))
            {
                return false;
            }

            if (Directory.Exists(directoryPath))
            {
                return true;
            }

            _ = OperatingSystem.IsWindows()
                ? Directory.CreateDirectory(directoryPath)
                : Directory.CreateDirectory(directoryPath, DirMode);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal static bool IsSymlink(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal static bool IsRegularExistingFile(string path)
    {
        if (IsSymlink(path) || Directory.Exists(path))
        {
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            return File.Exists(path);
        }

        var fd = PosixOpen(path, ReadOnlyNoFollowFlags());
        if (fd < 0)
        {
            return false;
        }

        var isSeekable = PosixLseek(fd, 0, SeekCur) >= 0;
        _ = PosixClose(fd);
        return isSeekable;
    }

    internal static bool AppendLine(string path, string line) =>
        AppendBytes(path, Encoding.UTF8.GetBytes(line + "\n"));

    internal static bool TryCreateEmpty(string path)
    {
        if (IsSymlink(path) || Directory.Exists(path) || File.Exists(path))
        {
            return false;
        }

        try
        {
            using var stream = CreateNewOwnerOnly(path);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal static string? ReadFirstLineIfRegular(string path)
    {
        if (IsSymlink(path) || Directory.Exists(path))
        {
            return null;
        }

        try
        {
            return OperatingSystem.IsWindows() ? ReadFirstLineWindows(path) : ReadFirstLineUnix(path);
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static bool TryGetRegularFileSize(string path, out long length)
    {
        length = 0;
        if (!IsRegularExistingFile(path))
        {
            return false;
        }

        try
        {
            length = new FileInfo(path).Length;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string? ReadFirstLineWindows(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var sr = new StreamReader(path, Encoding.UTF8);
        return sr.ReadLine();
    }

    private static string? ReadFirstLineUnix(string path)
    {
        var fd = PosixOpen(path, ReadOnlyNoFollowFlags());
        if (fd < 0)
        {
            return null;
        }

        if (PosixLseek(fd, 0, SeekCur) < 0)
        {
            _ = PosixClose(fd);
            return null;
        }

        using var handle = new SafeFileHandle(fd, ownsHandle: true);
        using var fs = new FileStream(handle, FileAccess.Read);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        return reader.ReadLine();
    }

    private static bool AppendBytes(string path, byte[] bytes)
    {
        if (OperatingSystem.IsWindows())
        {
            return AppendBytesWindows(path, bytes);
        }

        if (TryAppendExistingUnix(path, bytes))
        {
            return true;
        }

        if (IsSymlink(path) || Directory.Exists(path) || File.Exists(path))
        {
            return false;
        }

        try
        {
            using var stream = CreateNewOwnerOnly(path);
            stream.Write(bytes);
            stream.Flush();
            return true;
        }
        catch (IOException)
        {
            return TryAppendExistingUnix(path, bytes);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryAppendExistingUnix(string path, byte[] bytes)
    {
        var fd = PosixOpen(path, WriteAppendNoFollowFlags());
        if (fd < 0)
        {
            return false;
        }

        if (PosixLseek(fd, 0, SeekCur) < 0)
        {
            _ = PosixClose(fd);
            return false;
        }

        try
        {
            using var handle = new SafeFileHandle(fd, ownsHandle: true);
            using var fs = new FileStream(handle, FileAccess.Write);
            fs.Write(bytes);
            fs.Flush();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool AppendBytesWindows(string path, byte[] bytes)
    {
        if (IsSymlink(path) || Directory.Exists(path))
        {
            return false;
        }

        try
        {
            using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            fs.Write(bytes);
            fs.Flush();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static FileStream CreateNewOwnerOnly(string path)
    {
        var opts = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.ReadWrite,
        };
        if (!OperatingSystem.IsWindows())
        {
            opts.UnixCreateMode = FileMode0600;
        }

        return new FileStream(path, opts);
    }

    private static int WriteAppendNoFollowFlags()
    {
        if (OperatingSystem.IsMacOS())
        {
            return 0x0001 | 0x0004 | 0x0008 | 0x0100;
        }

        var noFollow = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? 0x10000 : 0x20000;
        return 0x0001 | 0x0400 | 0x0800 | noFollow;
    }

    private static int ReadOnlyNoFollowFlags()
    {
        if (OperatingSystem.IsMacOS())
        {
            return 0x0004 | 0x0100;
        }

        var noFollow = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? 0x10000 : 0x20000;
        return 0x0800 | noFollow;
    }

    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int PosixOpen(string path, int flags);

    [LibraryImport("libc", EntryPoint = "lseek")]
    private static partial long PosixLseek(int fd, long offset, int whence);

    [LibraryImport("libc", EntryPoint = "close")]
    private static partial int PosixClose(int fd);
}
