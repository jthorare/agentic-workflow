using System.Diagnostics;

namespace Aw.Sindri.Cli.Adapters;

/// <summary>Looks at another process.</summary>
internal static class ProcessLook
{
    /// <summary>Whether a process with that id runs.</summary>
    /// <param name="pid">The process id.</param>
    /// <returns>False when there is none, or it ended while it was read.</returns>
    internal static bool Running(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
