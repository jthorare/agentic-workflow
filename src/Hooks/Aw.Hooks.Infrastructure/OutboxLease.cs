using System.Globalization;
using System.Runtime.InteropServices;

namespace Aw.Hooks.Infrastructure;

// The Bash fallback and other providers still use config/lib/locks.sh. They must
// see a directory with a pid, never a persistent flock file at the same path.
internal sealed partial class OutboxLease(string path) : IDisposable
{
    internal static OutboxLease? TryAcquire(string path, DateTimeOffset now)
    {
        if (File.Exists(path) || (Directory.Exists(path) && !Reclaim(path, now)))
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

    // A crashed release can leave a bare directory. A crashed reclaim leaves its own PID in the marker name.
    private static bool Reclaim(string directory, DateTimeOffset now)
    {
        if (OperatingSystem.IsWindows() || SafeRegularFile.IsSymlink(directory))
        {
            return false;
        }

        try
        {
            var holder = Path.Combine(directory, "pid");
            var entries = Directory.GetFileSystemEntries(directory);
            var cleared = entries.Length switch
            {
                // Bash writes pid after mkdir. A fresh empty directory may still belong to a live writer.
                0 => Directory.GetLastWriteTimeUtc(directory) <= now.UtcDateTime.AddMinutes(-2),
                1 when entries[0] == holder => ClaimDeadOwner(holder),
                _ => ClearDeadClaims(entries, holder),
            };
            if (!cleared)
            {
                return false;
            }

            Directory.Delete(directory);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static bool Dead(string? value)
    {
        const int NoSuchProcess = 3; // ESRCH on Linux and macOS. EPERM is not proof of death.
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var pid)
            && pid > 1 && Kill(pid, 0) != 0 && Marshal.GetLastPInvokeError() == NoSuchProcess;
    }

    private static bool DeadClaim(string path)
    {
        var parts = Path.GetFileName(path).Split('.');
        return parts.Length == 3 && (parts[0] == "owner" || parts[0] == "pid") && parts[1] == "reclaim"
            && Dead(parts[2]) && SafeRegularFile.IsRegularExistingFile(path);
    }

    private static bool ClearDeadClaims(string[] entries, string holder)
    {
        if (!entries.All(DeadClaim))
        {
            return false;
        }

        foreach (var entry in entries)
        {
            // Only one waiter may win the move. If it dies, its marker can itself be recovered.
            File.Delete(Claim(entry, holder));
        }
        return true;
    }

    private static string Claim(string entry, string holder)
    {
        var claim = string.Create(CultureInfo.InvariantCulture, $"{holder}.reclaim.{Environment.ProcessId}");
        File.Move(entry, claim);
        return claim;
    }

    private static bool ClaimDeadOwner(string holder)
    {
        var line = SafeRegularFile.ReadText(holder);
        if (!Dead(line?.TrimEnd()))
        {
            return false;
        }

        // As in locks.sh, restore the marker if the directory changed owners during our liveness check.
        var claim = Claim(holder, holder);
        if (!string.Equals(SafeRegularFile.ReadText(claim), line, StringComparison.Ordinal))
        {
            File.Move(claim, holder);
            return false;
        }

        File.Delete(claim);
        return true;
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
