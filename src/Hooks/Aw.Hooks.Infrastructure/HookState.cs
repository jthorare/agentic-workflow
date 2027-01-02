using System.Diagnostics;
using System.Runtime.InteropServices;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Infrastructure;

internal sealed partial class HookState(HooksSettings settings, TimeProvider clock) : IHookState
{
    public string Physical(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.GetFullPath(path);
        }

        var ptr = RealPath(path, 0);
        if (ptr == 0)
        {
            return Path.GetFullPath(path);
        }

        try { return Marshal.PtrToStringUTF8(ptr) ?? path; }
        finally { Free(ptr); }
    }

    [LibraryImport("libc", EntryPoint = "realpath", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint RealPath(string path, nint buffer);

    [LibraryImport("libc", EntryPoint = "free")]
    private static partial void Free(nint address);

    public string? Read(string path) => SafeRegularFile.ReadText(path);

    public (string Text, long Length, string? Earlier)? ReadTranscript(string path, long minimumLength = 0, bool usage = false) =>
        SafeRegularFile.ReadTranscript(path, minimumLength, usage: usage);
    public string? ResolveEnvOrStateSubdir(string envVar, string subDir) => settings.ResolveEnvOrStateSubdir(envVar, subDir);

    public bool Save(string path, string text)
    {
        if (!Prepare(path))
        {
            return false;
        }

        var temp = Path.Combine(Path.GetDirectoryName(path) ?? ".", Path.GetRandomFileName());
        try
        {
            using (var writer = new StreamWriter(SafeRegularFile.CreateNewOwnerOnly(temp)))
            {
                writer.Write(text);
            }

            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception) { return false; }
        finally { SafeRegularFile.TryDelete(temp); }
    }

    public bool Append(string path, string line) => Prepare(path) && SafeRegularFile.AppendLine(path, line);

    private static bool Prepare(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(dir) || SafeRegularFile.IsSymlink(path))
        {
            return false;
        }

        var parent = Path.GetDirectoryName(dir);
        if (parent != null && SafeRegularFile.IsSymlink(parent))
        {
            return false;
        }

        return SafeRegularFile.EnsureOwnerDirectory(dir);
    }

    public IDisposable? Acquire(string path, int waitMs)
    {
        if (!Prepare(path))
        {
            return null;
        }

        if (path.EndsWith('/'))
        {
            path = OperatingSystem.IsWindows() ? path + ".lease" : path.TrimEnd('/');
        }

        var outbox = path.EndsWith(".jsonl.lock", StringComparison.Ordinal);
        if (!outbox)
        {
            _ = SafeRegularFile.TryCreateEmpty(path);
        }

        var start = Stopwatch.GetTimestamp();
        do
        {
            var lease = outbox ? OutboxLease.TryAcquire(path, clock.GetUtcNow()) : SafeRegularFile.Lock(path);
            if (lease != null || waitMs == 0)
            {
                return lease;
            }

            _ = SpinWait.SpinUntil(static () => false, 5);
        } while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < waitMs);
        return null;
    }

    public void Remove(string path) => SafeRegularFile.TryDelete(path);
    public bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
    public bool HasProblem(string root, string session) => Directory.Exists(root) && !SafeRegularFile.IsSymlink(root)
        && Directory.EnumerateDirectories(root).Any(d => !SafeRegularFile.IsSymlink(d) && File.Exists(Path.Combine(d, session + ".json")));

    public long Stamp(string path) => File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeSeconds() : 0;

    public bool Executable(string command)
    {
        if (command.Contains('/', StringComparison.Ordinal))
        {
            return CanExecute(command);
        }

        return (settings.Get("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => CanExecute(Path.Combine(dir, command)));
    }

    // Ask the OS for this user's execute permission, including group membership and ACLs.
    [LibraryImport("libc", EntryPoint = "access", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Access(string path, int mode);

    internal static bool CanExecute(string path) => File.Exists(path) && (OperatingSystem.IsWindows() || Access(path, 1) == 0);

    public void Prune() => StateRetentionGc.Run(settings, clock.GetUtcNow());
    public void PruneSessions() => StateRetentionGc.PruneSessions(settings, clock.GetUtcNow());
    public void PruneSeen() => StateRetentionGc.PruneSeen(settings, clock.GetUtcNow());
    public void Notify() => WinchNotifier.Notify(settings);
    public bool OwnAgent() => Ancestors.OwnAgent(settings);
    public (int? Pid, long? Start) Agent(string provider) => Ancestors.Agent(provider);
    public IReadOnlyList<string> Images(string hook, string cwd, IReadOnlyList<string> paths) => ImagePathCollector.Collect(this, settings, hook, cwd, paths);
    public IReadOnlyList<string> Images(string hook, string cwd, string text) => ImagePathCollector.Collect(this, settings, hook, cwd, text);
}
