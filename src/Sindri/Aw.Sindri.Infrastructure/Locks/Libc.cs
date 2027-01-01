using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Aw.Sindri.Infrastructure.Locks;

/// <summary>
/// mkdir fails with EEXIST when the directory is there, which makes it the mutex the shell tools use (config/lib/locks.sh);
/// Directory.CreateDirectory succeeds on an existing directory, so it can't take a lock.
/// </summary>
internal static partial class Libc
{
    /// <summary>errno for "file exists" (the same value on macOS and Linux).</summary>
    internal const int AlreadyExists = 17;

    /// <summary>errno for "no such process" (the same value on macOS and Linux).</summary>
    internal const int NoSuchProcess = 3;

    /// <summary>errno for "operation not permitted": the process is there but belongs to someone else (the same value on macOS and Linux).</summary>
    internal const int NotPermitted = 1;

    private const string Library = "libc";

    private const int NoSuchFile = 2;       // the same number on macOS and Linux
    private const int NotADirectory = 20;   // the same number on macOS and Linux
    private const int LinuxReadNoWait = 0x800 | 0x80000;     // O_RDONLY | O_NONBLOCK | O_CLOEXEC
    private const int MacReadNoWait = 0x4 | 0x1000000;       // the same three on macOS

    private const int LinuxAppend = 0x1 | 0x400 | 0x80000;  // O_WRONLY | O_APPEND | O_CLOEXEC
    private const int MacAppend = 0x1 | 0x8 | 0x1000000;     // the same three on macOS

    private const int GetDescriptorFlags = 1;            // F_GETFD, the same on macOS and Linux
    private const int GetFlags = 3;      // F_GETFL, the same on macOS and Linux
    private const nuint LinuxCloseOnExec = 0x5451;       // FIOCLEX
    private const nuint MacCloseOnExec = 0x20006601;     // FIOCLEX on macOS
    private const int AccessMode = 0x3;  // O_ACCMODE: 0 is read-only

    private const int SigTtou = 22;   // the same number on macOS and Linux

    private static readonly nint _sigIgnore = 1;

    static Libc()
    {
        NativeLibrary.SetDllImportResolver(typeof(Libc).Assembly, Resolve);
    }

    /// <summary>
    /// Ends this process at once with <paramref name="code"/> ('_exit'): no exit handler, finalizer or other thread can hold it up, and whoever watches
    /// the process (launchd restarts a serve that ends unsuccessfully) sees the code. Elsewhere than macOS and Linux the process is killed.
    /// </summary>
    /// <param name="code">The exit code.</param>
    internal static void EndProcess(int code)
    {
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsLinux())
        {
            ExitNow(code);
        }

        using var self = System.Diagnostics.Process.GetCurrentProcess();
        self.Kill();
    }

    /// <summary>errno for "function not implemented": this OS or file system has no atomic swap.</summary>
    internal const int NotImplemented = 38;   // Linux ENOSYS; macOS reports its own value (78), which only matters as "not zero"

    private const int AtFdCwd = -100;   // Linux AT_FDCWD
    private const uint SwapFlag = 2;    // Linux RENAME_EXCHANGE and macOS RENAME_SWAP are both 2

    /// <summary>Swaps two existing files in one step ('renameat2' with RENAME_EXCHANGE on Linux, 'renamex_np' with RENAME_SWAP on macOS): afterwards each path holds the other's file.</summary>
    /// <param name="first">One file.</param>
    /// <param name="second">The other file, on the same file system.</param>
    /// <returns>0 when swapped, else the errno (the file system or the OS has no swap, or a path is missing).</returns>
    internal static int SwapFiles(string first, string second)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
        {
            return NotImplemented;
        }

        try
        {
            var done = OperatingSystem.IsMacOS() ? RenamexNp(first, second, SwapFlag) : Renameat2(AtFdCwd, first, AtFdCwd, second, SwapFlag);
            return done == 0 ? 0 : Marshal.GetLastPInvokeError();
        }
        catch (EntryPointNotFoundException)
        {
            return NotImplemented;
        }
    }

    /// <summary>Creates one directory atomically.</summary>
    /// <param name="path">The directory; its parent must exist.</param>
    /// <returns>0, or the errno when it failed (<see cref="AlreadyExists"/> when it is there).</returns>
    internal static int MakeDirectory(string path) =>
        Mkdir(path, Convert.ToUInt32("777", 8)) == 0 ? 0 : Marshal.GetLastPInvokeError();

    /// <summary>Sends a signal to a process, or to a whole process group when <paramref name="pid"/> is negative.</summary>
    /// <param name="pid">The process id, or minus the process group id.</param>
    /// <param name="signal">The signal number; 0 only asks whether the target exists.</param>
    /// <returns>0, or the errno when it failed (<see cref="NoSuchProcess"/> when nothing is there).</returns>
    internal static int Signal(int pid, int signal) =>
        Kill(pid, signal) == 0 ? 0 : Marshal.GetLastPInvokeError();

    /// <summary>Opens a file for reading and never waits for another process, as a plain open of a pipe does.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The open file.</returns>
    /// <exception cref="FileNotFoundException">Nothing is there.</exception>
    /// <exception cref="IOException">It can't be opened.</exception>
    internal static SafeFileHandle OpenWithoutWaiting(string path)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
        {
            return File.OpenHandle(path);
        }

        var file = Open(path, OperatingSystem.IsMacOS() ? MacReadNoWait : LinuxReadNoWait);
        if (file >= 0)
        {
            return new SafeFileHandle(file, ownsHandle: true);
        }

        var error = Marshal.GetLastPInvokeError();
        throw error is NoSuchFile or NotADirectory ? new FileNotFoundException(Marshal.GetPInvokeErrorMessage(error)) : new IOException(Marshal.GetPInvokeErrorMessage(error));
    }

    /// <summary>Opens an existing file so that every write goes to its end, whoever else writes it ('open' with O_APPEND, which .NET's append mode doesn't use).</summary>
    /// <param name="path">The file.</param>
    /// <returns>The descriptor.</returns>
    /// <exception cref="IOException">It can't be opened.</exception>
    internal static SafeFileHandle OpenToAppend(string path)
    {
        var file = Open(path, OperatingSystem.IsMacOS() ? MacAppend : LinuxAppend);
        return file >= 0 ? new SafeFileHandle(file, ownsHandle: true) : throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));
    }

    /// <summary>
    /// Points <paramref name="descriptor"/> at what <paramref name="target"/> has open, in one step ('dup2'): a write sees the old file or the new one.
    /// The descriptor stays closed to started programs if it was: 'dup2' clears that mark.
    /// </summary>
    /// <param name="descriptor">The descriptor to move.</param>
    /// <param name="target">The open file.</param>
    /// <exception cref="IOException">The system refused.</exception>
    internal static void PointAt(int descriptor, SafeFileHandle target)
    {
        var keptFromChildren = ClosesOnExec(descriptor);
        if (Dup2((int)target.DangerousGetHandle(), descriptor) < 0 || (keptFromChildren && Ioctl(descriptor, OperatingSystem.IsMacOS() ? MacCloseOnExec : LinuxCloseOnExec) < 0))
        {
            throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));
        }
    }

    /// <summary>Whether the descriptor is open for writing ('fcntl' F_GETFL).</summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <returns>False for a read-only or closed one.</returns>
    internal static bool IsWritable(int descriptor) => Fcntl(descriptor, GetFlags) is var flags && flags >= 0 && (flags & AccessMode) != 0;

    /// <summary>Whether a program that this process starts gets the descriptor closed ('fcntl' F_GETFD).</summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <returns>True when it is marked close-on-exec.</returns>
    internal static bool ClosesOnExec(int descriptor) => Fcntl(descriptor, GetDescriptorFlags) is var flags && flags >= 0 && (flags & 1) != 0;

    /// <summary>The process group id of this process.</summary>
    /// <returns>The group id.</returns>
    internal static int OwnGroup() => GetPgrp();

    /// <summary>Makes this process's group the terminal's foreground group again, when <paramref name="fromGroup"/> (a group that has ended) still holds it. Best effort: no terminal, or another foreground group, changes nothing.</summary>
    /// <param name="fromGroup">The process group that was given the terminal.</param>
    internal static void TakeForeground(int fromGroup)
    {
        try
        {
            using var tty = File.OpenHandle("/dev/tty", FileMode.Open, FileAccess.ReadWrite);
            var fd = (int)tty.DangerousGetHandle();
            if (TcGetPgrp(fd) != fromGroup)
            {
                return;
            }

            var previous = SetSignal(SigTtou, _sigIgnore);   // why: a background process that calls tcsetpgrp gets SIGTTOU, which stops it
            _ = TcSetPgrp(fd, GetPgrp());
            _ = SetSignal(SigTtou, previous);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // no controlling terminal (piped, --json, a service): nothing was handed over
        }
    }

    [LibraryImport(Library, EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Open(string path, int flags);

    [LibraryImport(Library, EntryPoint = "dup2", SetLastError = true)]
    private static partial int Dup2(int descriptor, int target);

    // ioctl and fcntl are variadic; FIOCLEX, F_GETFD and F_GETFL pass nothing further
    [LibraryImport(Library, EntryPoint = "ioctl", SetLastError = true)]
    private static partial int Ioctl(int descriptor, nuint request);

    // fcntl: F_GETFL passes no third argument, so two declared ones are right on every platform
    [LibraryImport(Library, EntryPoint = "fcntl", SetLastError = true)]
    private static partial int Fcntl(int descriptor, int command);

    [LibraryImport(Library, EntryPoint = "getpgrp")]
    private static partial int GetPgrp();

    [LibraryImport(Library, EntryPoint = "kill", SetLastError = true)]
    private static partial int Kill(int pid, int signal);

    [LibraryImport(Library, EntryPoint = "tcgetpgrp")]
    private static partial int TcGetPgrp(int fd);

    [LibraryImport(Library, EntryPoint = "_exit")]
    private static partial void ExitNow(int status);

    [LibraryImport(Library, EntryPoint = "tcsetpgrp")]
    private static partial int TcSetPgrp(int fd, int pgrp);

    [LibraryImport(Library, EntryPoint = "signal")]
    private static partial nint SetSignal(int signal, nint handler);

    [LibraryImport(Library, EntryPoint = "mkdir", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Mkdir(string path, uint mode);

    [LibraryImport(Library, EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Renameat2(int oldDirectory, string oldPath, int newDirectory, string newPath, uint flags);

    [LibraryImport(Library, EntryPoint = "renamex_np", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenamexNp(string from, string to, uint flags);

    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(name, Library, StringComparison.Ordinal))
        {
            return IntPtr.Zero;
        }

        return OperatingSystem.IsMacOS() ? NativeLibrary.Load("/usr/lib/libSystem.dylib")
            : OperatingSystem.IsLinux() ? NativeLibrary.Load("libc.so.6")
            : throw new PlatformNotSupportedException("the heavy-job lock needs macOS or Linux (the C library's mkdir)");
    }
}
