using System.Diagnostics;
using System.Globalization;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Infrastructure.Locks;
using Microsoft.Win32.SafeHandles;

namespace Aw.Sindri.Infrastructure.Control;

/// <summary>
/// Rotation of serve's log in 'logs/' from inside serve (issue 7354). Whoever started serve (the CLI's shell, the app, launchd, a systemd unit) opened the log and
/// handed it over as stdout and stderr, so only serve can move its own writes: the log is renamed, a new one is opened, and every descriptor of this process
/// that wrote the old one is pointed at it in one step each. Nothing is copied or cut short, so no line is lost: until the switch, writes land in the renamed
/// file. .NET writes the console through duplicates of stdout and stderr, so moving those two alone would leave serve's own lines in the old file.
/// </summary>
internal sealed class ServeLogRotation : IServeLog
{
    /// <summary>The size from which the log is rotated.</summary>
    internal const long Limit = 50 * 1024 * 1024;

    /// <summary>How many old files stay: 'serve.log.1' (the newest) to 'serve.log.3'.</summary>
    internal const int Kept = 3;

    private readonly IReadOnlyList<string> _logs;
    private readonly long _limit;
    private readonly IReadOnlyList<int> _standard;

    public ServeLogRotation(SindriSettings settings)
        : this(settings, Limit, [1, 2])
    {
    }

    /// <summary>The rotation for a process whose output is on <paramref name="standard"/>.</summary>
    /// <param name="settings">Where the logs are: 'serve.log', and 'serve-daemon.log' for the job of 'sindri serve install-daemon'.</param>
    /// <param name="limit">The size from which a log is rotated.</param>
    /// <param name="standard">Serve's stdout and stderr: a log is this process's own when one of them holds it.</param>
    internal ServeLogRotation(SindriSettings settings, long limit, IReadOnlyList<int> standard)
    {
        _logs = [Path.Combine(settings.Home, "logs", "serve.log"), Path.Combine(settings.Home, "logs", "serve-daemon.log")];
        _limit = limit;
        _standard = standard;
    }

    public bool Rotate() => _logs.Any(RotateOne);   // serve writes one of them

    private bool RotateOne(string path)
    {
        if (!(OperatingSystem.IsMacOS() || OperatingSystem.IsLinux()) || new FileInfo(path) is not { Exists: true } log || log.Length < _limit
            || Holding(path, _standard).Length == 0)
        {
            return false;
        }

        // the new file is made and opened before anything is renamed: a full disk or a lack of descriptors leaves the old files as they are
        var next = path + ".next";
        Create(next);
        using var opened = Libc.OpenToAppend(next);
        for (var old = Kept - 1; old >= 1; old--)
        {
            if (File.Exists(Old(path, old)))
            {
                File.Move(Old(path, old), Old(path, old + 1), overwrite: true);
            }
        }

        File.Move(path, Old(path, 1), overwrite: true);
        SwitchTo(path, next, opened);
        return true;
    }

    private static string Old(string path, int number) => string.Create(CultureInfo.InvariantCulture, $"{path}.{number}");

    private static void Create(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.ReadWrite | FileShare.Delete };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        new FileStream(path, options).Dispose();
    }

    private void SwitchTo(string path, string next, SafeFileHandle opened)
    {
        SafeFileHandle? theirs = null;
        try
        {
            File.Move(next, path);
        }
        catch (IOException) when (File.Exists(path))
        {
            // a second serve or a starter opened the name again in between: its lines stay, and serve writes there too
            theirs = Libc.OpenToAppend(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            File.Move(Old(path, 1), path);   // the writes still go there, so it keeps its name and the next pass tries again
            throw;
        }

        using (theirs)
        {
            // stdout and stderr first: a duplicate made from here on already leads to the new file, and the list below finds the older ones
            Move(Holding(Old(path, 1), _standard), theirs ?? opened);
            Move(Holding(Old(path, 1), OpenDescriptors()), theirs ?? opened);
        }
    }

    private static void Move(IEnumerable<int> descriptors, SafeFileHandle next)
    {
        foreach (var descriptor in descriptors)
        {
            Libc.PointAt(descriptor, next);
        }
    }

    private static int[] OpenDescriptors() =>
    [
        .. Directory.EnumerateFileSystemEntries(OperatingSystem.IsMacOS() ? "/dev/fd" : "/proc/self/fd")
            .Select(static entry => int.TryParse(Path.GetFileName(entry), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1)
            .Where(static number => number >= 0),
    ];

    // Which of these descriptors write this very file? A time that no file has (and that a file system with 32-bit times holds) is set on the name and looked for on each descriptor: the same on macOS and
    // Linux, where reading a descriptor's path differs. It is the access time, which a write doesn't change, and only the log is touched.
    private static int[] Holding(string path, IEnumerable<int> descriptors)
    {
        var mark = new DateTime(2037, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddTicks(Stopwatch.GetTimestamp() % TimeSpan.TicksPerDay);
        File.SetLastAccessTimeUtc(path, mark);
        return [.. descriptors.Where(descriptor => Carries(descriptor, mark) && Libc.IsWritable(descriptor))];
    }

    private static bool Carries(int descriptor, DateTime mark)
    {
        try
        {
            using var handle = new SafeFileHandle(descriptor, ownsHandle: false);
            return File.GetLastAccessTimeUtc(handle) == mark;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;   // closed since it was listed
        }
    }
}
