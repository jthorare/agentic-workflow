using System.Diagnostics;
using System.Globalization;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Infrastructure.Locks;
using Microsoft.Win32.SafeHandles;

namespace Aw.Sindri.Infrastructure.Control;

/// <summary>
/// Rotation of 'logs/serve.log' from inside serve (issue 7354). Whoever started serve (the CLI's shell, the app, launchd, a systemd unit) opened the log and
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

    private readonly string _path;
    private readonly long _limit;
    private readonly IReadOnlyList<int> _standard;

    public ServeLogRotation(SindriSettings settings)
        : this(Path.Combine(settings.Home, "logs", "serve.log"), Limit, [1, 2])
    {
    }

    /// <summary>The rotation of <paramref name="path"/> for a process whose output is on <paramref name="standard"/>.</summary>
    /// <param name="path">The log.</param>
    /// <param name="limit">The size from which it is rotated.</param>
    /// <param name="standard">Serve's stdout and stderr: the log is this process's own when one of them holds it.</param>
    internal ServeLogRotation(string path, long limit, IReadOnlyList<int> standard)
    {
        _path = path;
        _limit = limit;
        _standard = standard;
    }

    public bool Rotate()
    {
        if (!(OperatingSystem.IsMacOS() || OperatingSystem.IsLinux()) || new FileInfo(_path) is not { Exists: true } log || log.Length < _limit
            || Holding(_path, _standard).Length == 0)
        {
            return false;
        }

        for (var old = Kept - 1; old >= 1; old--)
        {
            if (File.Exists(Old(old)))
            {
                File.Move(Old(old), Old(old + 1), overwrite: true);
            }
        }

        File.Move(_path, Old(1), overwrite: true);
        SwitchToNew();
        return true;
    }

    private string Old(int number) => string.Create(CultureInfo.InvariantCulture, $"{_path}.{number}");

    private void SwitchToNew()
    {
        try
        {
            // OpenOrCreate: a second serve or a starter may have opened the name again in between, and its lines stay
            var create = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.Write, Share = FileShare.ReadWrite | FileShare.Delete };
            if (!OperatingSystem.IsWindows())
            {
                create.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            new FileStream(_path, create).Dispose();
            using var next = Libc.OpenToAppend(_path);

            // stdout and stderr first: a duplicate made from here on already leads to the new file, and the list below finds the older ones
            Move(Holding(Old(1), _standard), next);
            Move(Holding(Old(1), OpenDescriptors()), next);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!File.Exists(_path))
            {
                File.Move(Old(1), _path);   // the writes still go there, so it keeps its name and the next pass tries again
            }

            throw;
        }
    }

    private static void Move(IEnumerable<int> descriptors, SafeFileHandle next)
    {
        foreach (var descriptor in descriptors)
        {
            Libc.PointAt(descriptor, next);
        }
    }

    private static IEnumerable<int> OpenDescriptors() =>
        Directory.EnumerateFileSystemEntries(OperatingSystem.IsMacOS() ? "/dev/fd" : "/proc/self/fd")
            .Select(static entry => int.TryParse(Path.GetFileName(entry), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1)
            .Where(static number => number >= 0)
            .ToArray();

    // Which of these descriptors write this very file? A time that no file has is set on the name and looked for on each descriptor: the same on macOS and
    // Linux, where reading a descriptor's path differs. It is the access time, which a write doesn't change, and only the log is touched.
    private static int[] Holding(string path, IEnumerable<int> descriptors)
    {
        var mark = new DateTime(2200, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddTicks(Stopwatch.GetTimestamp() % TimeSpan.TicksPerDay);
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
