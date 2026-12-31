using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Aw.Hooks.Core.Model;
using Microsoft.Win32.SafeHandles;

namespace Aw.Hooks.Infrastructure;

// The group is created by posix_spawn before exec. Never use a parent-side setpgid.
internal sealed partial class ProcessTreeWatchdog(ProcessTreeWatchdog.GroupSignals signals) : IDisposable
{
    internal sealed record GroupSignals(Func<int, (int Target, int Own)> Groups, Action<int, int> Send);

    private readonly List<nint> _allocations = [];
    private readonly List<SafeFileHandle> _handles = [];
    private readonly Lock _gate = new();
    private int _pid;
    private int _stopped;
    private int _forwarded;
    private nint _actions;
    private nint _attributes;

    internal static async Task<ProcessRunResult> Run(ProcessStartInfo info, ProcessRunRequest request, GroupSignals? sender, CancellationToken ct)
    {
        using var tree = new ProcessTreeWatchdog(sender ?? new(pid => (pid, Group()), (pid, signal) => _ = Kill(pid, signal)));
        var hostTerminated = false;
        void OnSignal(PosixSignalContext context)
        {
            context.Cancel = true;
            if (request.ForwardHostSignals)
            {
                tree.Forward(context.Signal == PosixSignal.SIGTERM ? 15 : 2);
                return;
            }

            Volatile.Write(ref hostTerminated, true);
            tree.Stop();
        }

        using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSignal);
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, OnSignal);
        using var timeout = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        await using var cancel = linked.Token.Register(tree.Stop).ConfigureAwait(false);
        var result = await tree.Execute(info, request, timeout, ct).ConfigureAwait(false);
        return Volatile.Read(ref hostTerminated) ? result with { HostTerminated = true } : result;
    }

    private async Task<ProcessRunResult> Execute(ProcessStartInfo info, ProcessRunRequest request, CancellationTokenSource timeout, CancellationToken ct)
    {
        var (stdin, stdout, stderr) = Prepare(info);
        var argv = Strings([info.FileName, .. info.ArgumentList]);
        var env = Strings(info.Environment.Select(x => x.Key + "=" + x.Value));
        lock (_gate)
        {
            if (_stopped != 0 || Spawn(out var child, info.FileName, _actions, _attributes, argv, env) != 0)
            {
                return new(127, "", "", 0, 0);
            }
            _pid = child;
        }
        timeout.CancelAfter(request.Timeout ?? Timeout.InfiniteTimeSpan);
        foreach (var fd in _handles.Where(h => h != stdin && h != stdout && h != stderr))
        {
            fd.Dispose();
        }

        using var drain = new CancellationTokenSource();
        var outputStream = new FileStream(stdout, FileAccess.Read);
        await using var closeOutput = outputStream.ConfigureAwait(false);
        var errorStream = new FileStream(stderr, FileAccess.Read);
        await using var closeError = errorStream.ConfigureAwait(false);
        var output = ProcessRunner.DrainStreamAsync(outputStream, drain.Token);
        var error = ProcessRunner.DrainStreamAsync(errorStream, drain.Token);
        var input = Task.Run(() => Feed(stdin, request.StdinText), CancellationToken.None);
        var status = Wait();
        // Once the direct child exits, a grandchild holding a pipe cannot change its exit status.
        var timedOut = (status & 127) != 0 && timeout.IsCancellationRequested;
        await ProcessRunner.StopAndDrainPumpsAsync(drain, Task.WhenAll(output, error, input), TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        var bytes = output.IsCompletedSuccessfully ? await output.ConfigureAwait(false) : [];
        var errors = error.IsCompletedSuccessfully ? await error.ConfigureAwait(false) : [];
        return Result(status, timedOut, bytes, errors);
    }

    private static ProcessRunResult Result(int status, bool timedOut, byte[] bytes, byte[] errors)
    {
        var code = (status & 127) == 0 ? (status >> 8) & 255 : 128 + (status & 127);
        return new(timedOut ? 124 : code, Encoding.UTF8.GetString(bytes), Encoding.UTF8.GetString(errors), bytes.Length, errors.Length, timedOut);
    }

    private int Wait()
    {
        // P_PID, WEXITED | WNOWAIT: keep the leader's PID reserved until Stop has finished.
        var options = 4 | (OperatingSystem.IsMacOS() ? 0x20 : 0x01000000);
        var info = Allocate(256);
        while (WaitId(1, _pid, info, options) < 0)
        {
            if (Marshal.GetLastPInvokeError() != 4) { throw new IOException("Cannot observe hook child exit."); }
        }
        Stop(leaderExited: true);
        int status;
        while (WaitPid(_pid, out status, 0) < 0)
        {
            if (Marshal.GetLastPInvokeError() != 4) { throw new IOException("Cannot wait for hook child."); }
        }
        return status;
    }

    private static void Feed(SafeFileHandle handle, string? input)
    {
        try
        {
            using var stream = new FileStream(handle, FileAccess.Write);
            if (!string.IsNullOrEmpty(input))
            {
                stream.Write(Encoding.UTF8.GetBytes(input));
            }
        }
        catch (IOException) { /* The command exited without reading its stdin. */ }
    }

    private (SafeFileHandle, SafeFileHandle, SafeFileHandle) Prepare(ProcessStartInfo info)
    {
        // Opaque libc structs (pointers on Darwin, inline storage on glibc and musl).
        _actions = Allocate(1024);
        _attributes = Allocate(1024);
        Check(ActionsInit(_actions));
        Check(AttrInit(_attributes));
        Check(SetGroup(_attributes, 0));
        Check(SetFlags(_attributes, 2)); // POSIX_SPAWN_SETPGROUP
        if (info.WorkingDirectory.Length > 0)
        {
            Check(Chdir(_actions, info.WorkingDirectory));
        }
        return (Redirect(0), Redirect(1), Redirect(2));
    }

    private unsafe SafeFileHandle Redirect(int target)
    {
        var pair = stackalloc int[2];
        Check(Pipe(pair));
        var read = new SafeFileHandle(pair[0], ownsHandle: true);
        var write = new SafeFileHandle(pair[1], ownsHandle: true);
        _handles.Add(read);
        _handles.Add(write);
        Check(Dup(_actions, pair[target == 0 ? 0 : 1], target));
        Check(Close(_actions, pair[0]));
        Check(Close(_actions, pair[1]));
        return target == 0 ? write : read;
    }

    private static void Check(int rc)
    {
        if (rc != 0)
        {
            throw new IOException("Unable to initialize hook child.");
        }
    }

    internal static bool SafeGroup(int pid, int own) => pid > 1 && pid != own;

    private void Forward(int signal)
    {
        lock (_gate)
        {
            var (target, own) = signals.Groups(_pid);
            if (_stopped == 0 && SafeGroup(target, own) && Interlocked.Exchange(ref _forwarded, 1) == 0)
            {
                signals.Send(-target, signal);
            }
        }
    }

    private void Stop() => Stop(leaderExited: false);
    private void Stop(bool leaderExited)
    {
        lock (_gate)
        {
            var (target, own) = signals.Groups(_pid);
            if (Interlocked.Exchange(ref _stopped, 1) != 0 || !SafeGroup(target, own))
            {
                return;
            }
            signals.Send(-target, OperatingSystem.IsMacOS() ? 17 : 19);
            // Once the leader exits, its children have already been reparented.
            if (!leaderExited) { Sweep(_pid, 0); }

            signals.Send(-target, 9);
        }
    }

    private void Sweep(int pid, int depth)
    {
        if (depth > 64)
        {
            return;
        }

        try
        {
            foreach (var child in Ancestors.Children(pid))
            {
                if (child <= 1 || child == Environment.ProcessId)
                {
                    continue;
                }

                signals.Send(child, OperatingSystem.IsMacOS() ? 17 : 19);
                Sweep(child, depth + 1);
                signals.Send(child, 9);
            }
        }
        catch (Exception)
        {
            // A process may disappear mid-walk. The caller still kills the whole group.
            return;
        }
    }

    private nint Strings(IEnumerable<string> values)
    {
        var pointers = values.Select(value =>
        {
            if (value.Contains('\0', StringComparison.Ordinal))
            {
                throw new ArgumentException("NUL in process argument.");
            }

            var bytes = Encoding.UTF8.GetBytes(value + "\0");
            var ptr = Allocate(bytes.Length);
            Marshal.Copy(bytes, 0, ptr, bytes.Length);
            return ptr;
        }).Append(default).ToArray();
        var array = Allocate(pointers.Length * IntPtr.Size);
        Marshal.Copy(pointers, 0, array, pointers.Length);
        return array;
    }

    private nint Allocate(int size)
    {
        var ptr = Marshal.AllocHGlobal(size);
        _allocations.Add(ptr);
        return ptr;
    }

    public void Dispose()
    {
        foreach (var handle in _handles)
        {
            handle.Dispose();
        }

        if (_actions != 0)
        {
            _ = ActionsDestroy(_actions);
        }

        if (_attributes != 0)
        {
            _ = AttrDestroy(_attributes);
        }

        foreach (var ptr in _allocations)
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    [LibraryImport("libc", EntryPoint = "posix_spawnp", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Spawn(out int pid, string exe, nint actions, nint attributes, nint args, nint env);
    [LibraryImport("libc", EntryPoint = "posix_spawnattr_init")]
    private static partial int AttrInit(nint attr);
    [LibraryImport("libc", EntryPoint = "posix_spawnattr_destroy")]
    private static partial int AttrDestroy(nint attr);
    [LibraryImport("libc", EntryPoint = "posix_spawnattr_setpgroup")]
    private static partial int SetGroup(nint attr, int group);
    [LibraryImport("libc", EntryPoint = "posix_spawnattr_setflags")]
    private static partial int SetFlags(nint attr, short flags);
    [LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_init")]
    private static partial int ActionsInit(nint actions);
    [LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_destroy")]
    private static partial int ActionsDestroy(nint actions);
    [LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_adddup2")]
    private static partial int Dup(nint actions, int fd, int target);
    [LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_addclose")]
    private static partial int Close(nint actions, int fd);
    [LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_addchdir_np", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Chdir(nint actions, string dir);
    [LibraryImport("libc", EntryPoint = "pipe")]
    private static unsafe partial int Pipe(int* fds);
    [LibraryImport("libc", EntryPoint = "waitid", SetLastError = true)]
    private static partial int WaitId(int type, int pid, nint info, int options);
    [LibraryImport("libc", EntryPoint = "waitpid", SetLastError = true)]
    private static partial int WaitPid(int pid, out int status, int options);
    [LibraryImport("libc", EntryPoint = "getpgrp")]
    private static partial int Group();
    [LibraryImport("libc", EntryPoint = "kill")]
    private static partial int Kill(int pid, int signal);
}
