using System.Diagnostics;
using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Host.Daemon;

/// <summary>A serve that launchd runs in the owner's login session. This process isn't its parent, so it is watched by process id.</summary>
/// <param name="pid">Its process id, or 0 when launchd hasn't named one.</param>
/// <param name="exited">Whether launchd already said that it ended.</param>
/// <param name="log">The log its output is appended to.</param>
/// <param name="start">The log's length before this start: an earlier run's error line isn't this one's.</param>
/// <param name="found">Whether the job was running already.</param>
internal sealed class LoginJob(int pid, bool exited, string log, long start, bool found = false) : ILaunchedProcess
{
    /// <summary>Gets a value indicating whether the job was running already, so this start didn't load it.</summary>
    internal bool Found { get; } = found;

    public int Pid => pid;

    public string LogPath => log;

    public bool HasExited => exited || (pid > 0 && !Runs(pid));

    public string LastError() => File.Exists(log)
        ? Lines().LastOrDefault(static l => l.StartsWith("SND-", StringComparison.Ordinal)) ?? "no error line in the log"
        : "no log";

    public void Dispose()
    {
        // launchd owns the process
    }

    private static bool Runs(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;   // no process has this id
        }
    }

    private IEnumerable<string> Lines()
    {
        using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        _ = stream.Seek(stream.Length >= start ? start : 0, SeekOrigin.Begin);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }
}
