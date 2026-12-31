using System.Globalization;

namespace Aw.Hooks.Infrastructure;

// The Bash fallback and other providers still use config/lib/locks.sh. They must
// see a directory with a pid, never a persistent flock file at the same path.
internal sealed class OutboxLease(string path) : IDisposable
{
    internal static OutboxLease? TryAcquire(string path)
    {
        if (Directory.Exists(path) || File.Exists(path))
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
