namespace Aw.Hooks.Core.Ports;

/// <summary>Private on-disk state and host resources used by the built-in hooks.</summary>
public interface IHookState
{
    /// <summary>Returns the physical path, resolving intermediate links.</summary>
    public string Physical(string path);
    /// <summary>Reads a bounded regular file without following a symlink.</summary>
    public string? Read(string path);
    /// <summary>Returns the tail and any earlier assistant, or just the latest assistant or token count in usage mode, with the file size in bytes.</summary>
    public (string Text, long Length, string? Earlier)? ReadTranscript(string path, long minimumLength = 0, bool usage = false);
    /// <summary>Resolves an override or a directory below the state root.</summary>
    public string? ResolveEnvOrStateSubdir(string envVar, string subDir);
    /// <summary>Replaces a file atomically with owner-only permissions.</summary>
    public bool Save(string path, string text);
    /// <summary>Appends one private record.</summary>
    public bool Append(string path, string line);
    /// <summary>Acquires an exclusive lease or returns null on contention.</summary>
    public IDisposable? Acquire(string path, int waitMs);
    /// <summary>Removes a stale record.</summary>
    public void Remove(string path);
    /// <summary>Checks a local path.</summary>
    public bool Exists(string path);
    /// <summary>Finds an executable on the host.</summary>
    public bool Executable(string command);
    /// <summary>Checks for a session record in the problem feed.</summary>
    public bool HasProblem(string root, string session);
    /// <summary>Returns the modification time or zero for missing files.</summary>
    public long Stamp(string path);
    /// <summary>Performs bounded retention on session start.</summary>
    public void Prune();
    /// <summary>Prunes old fix task receipts after a prompt.</summary>
    public void PruneSeen();
    /// <summary>Removes expired session state and sync markers at turn start.</summary>
    public void PruneSessions();
    /// <summary>Notifies the current terminal owner.</summary>
    public void Notify();
    /// <summary>Returns whether the current process descends directly from the lane agent.</summary>
    public bool OwnAgent();
    /// <summary>Returns the ancestor agent identity for fleet state.</summary>
    public (int? Pid, long? Start) Agent(string provider);
    /// <summary>Collects checkout-local images mentioned in a prompt.</summary>
    public IReadOnlyList<string> Images(string hook, string cwd, string text);
    /// <summary>Validates literal Read paths from a single assistant turn.</summary>
    public IReadOnlyList<string> Images(string hook, string cwd, IReadOnlyList<string> paths);
}
