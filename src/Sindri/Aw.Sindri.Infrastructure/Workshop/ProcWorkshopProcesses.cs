using System.Buffers;
using System.Globalization;
using System.Text;
using Aw.Sindri.Infrastructure.Locks;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary><see cref="IWorkshopProcesses"/> from /proc.</summary>
internal sealed class ProcWorkshopProcesses : IWorkshopProcesses
{
    private const int ParentField = 1;
    private const int SessionField = 3;
    private const int StartField = 19;
    private const int EnvironLimit = 4 * 1024 * 1024;

    private readonly int _uid = OwnUid.Read();

    public string Boot { get; } = ReadBoot();

    public IReadOnlyList<WorkshopProcess>? Read(string run)
    {
        var mark = Encoding.ASCII.GetBytes(WorkshopEnvironment.Mark + "=" + run);
        var found = new List<WorkshopProcess>();
        foreach (var folder in Directory.EnumerateDirectories("/proc"))
        {
            if (int.TryParse(Path.GetFileName(folder), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && ProcFiles.RealUid(folder + "/status") == _uid && One(pid) is { } process)
            {
                found.Add(process with { Marked = Holds(folder + "/environ", mark) });
            }
        }

        return found;
    }

    public long? Started(int pid) => One(pid)?.Started;

    public IReadOnlyList<WorkshopListener> Listeners(int port) => ProcPortListeners.Read(port);

    public bool Signal(WorkshopProcess process, int signal)
    {
        if (Started(process.Pid) != process.Started)
        {
            return false;
        }

        _ = Libc.Signal(process.Pid, signal);
        return true;
    }

    // a zombie has ended: its parent only hasn't looked yet
    private static WorkshopProcess? One(int pid) =>
        ProcFiles.Stat(string.Create(CultureInfo.InvariantCulture, $"/proc/{pid}/stat")) is { Fields: { Length: > StartField } fields } && fields[0] is not ("Z" or "X")
            && int.TryParse(fields[ParentField], CultureInfo.InvariantCulture, out var parent) && int.TryParse(fields[SessionField], CultureInfo.InvariantCulture, out var session)
            && long.TryParse(fields[StartField], CultureInfo.InvariantCulture, out var started)
            ? new WorkshopProcess(pid, parent, session, started, Marked: false)
            : null;

    private static bool Holds(string environ, byte[] mark)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            using var file = File.OpenHandle(environ, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var kept = 0;
            for (long at = 0; at < EnvironLimit;)
            {
                var read = RandomAccess.Read(file, buffer.AsSpan(kept), at);
                if (read == 0)
                {
                    return false;
                }

                at += read;
                var text = buffer.AsSpan(0, kept + read);
                if (text.IndexOf(mark) >= 0)
                {
                    return true;
                }

                // why: the mark may lie across two reads, so the end of this one stays in front of the next
                kept = Math.Min(text.Length, mark.Length - 1);
                text[^kept..].CopyTo(buffer);
            }

            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;   // it ended, or it is not ours to read
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);   // it held other programs' environments
        }
    }

    private static string ReadBoot()
    {
        try
        {
            return File.ReadAllText("/proc/sys/kernel/random/boot_id").Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}
