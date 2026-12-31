using System.Globalization;
using System.Runtime.InteropServices;

namespace Aw.Hooks.Infrastructure;

// The Bash fallback and other providers still use config/lib/locks.sh. They must
// see a directory with a pid, never a persistent flock file at the same path.
internal sealed partial class OutboxLease(string path) : IDisposable
{
    internal static OutboxLease? TryAcquire(string path)
    {
        if (File.Exists(path) || (Directory.Exists(path) && !ReclaimDeadOwner(path)))
        {
            return null;
        }

        var staging = path + "." + Path.GetRandomFileName();
        if (!SafeRegularFile.EnsureOwnerDirectory(staging))
        {
            return null;
        }

        try
        {
            using (var writer = new StreamWriter(SafeRegularFile.CreateNewOwnerOnly(Path.Combine(staging, "pid"))))
            {
                writer.WriteLine(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            }

            Directory.Move(staging, path);
            return new OutboxLease(path);
        }
        catch (IOException)
        {
            Release(staging);
            return null;
        }
    }

    // Like locks.sh, only the waiter that moved and rechecked the dead owner's pid may remove the directory.
    private static bool ReclaimDeadOwner(string directory)
    {
        if (OperatingSystem.IsWindows() || SafeRegularFile.IsSymlink(directory))
        {
            return false;
        }

        var holder = Path.Combine(directory, "pid");
        var line = SafeRegularFile.ReadText(holder);
        const int noSuchProcess = 3; // ESRCH on Linux and macOS. EPERM is not proof of death.
        if (!int.TryParse(line?.TrimEnd(), NumberStyles.None, CultureInfo.InvariantCulture, out var pid)
            || pid <= 1 || Kill(pid, 0) == 0 || Marshal.GetLastPInvokeError() != noSuchProcess)
        {
            return false;
        }

        var claim = string.Create(CultureInfo.InvariantCulture, $"{holder}.reclaim.{Environment.ProcessId}");
        try
        {
            File.Move(holder, claim);
            if (!string.Equals(SafeRegularFile.ReadText(claim), line, StringComparison.Ordinal))
            {
                File.Move(claim, holder);
                return false;
            }

            SafeRegularFile.TryDelete(claim);
            Directory.Delete(directory);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static partial int Kill(int pid, int signal);

    private static void Release(string directory)
    {
        if (SafeRegularFile.IsSymlink(directory))
        {
            return;
        }

        SafeRegularFile.TryDelete(Path.Combine(directory, "pid"));
        try { Directory.Delete(directory); }
        catch (IOException) { /* Lost a race with the legacy lock reclaimer. */ }
    }

    public void Dispose() => Release(path);
}
