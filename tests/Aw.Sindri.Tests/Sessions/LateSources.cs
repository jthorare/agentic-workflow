using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>Every source of a pass over the fakes; the one named <see cref="Late"/> waits until released, so a test can make exactly it run past its share.</summary>
internal sealed class LateSources : IProcessTable, IUnixSockets, ITmuxServers, IClaudeSessionRecords, IFleetStates, IDisposable
{
    private readonly ManualResetEventSlim _gate = new(initialState: false);
    private int _skip;

    public FakeProcessTable Table { get; } = new();

    public FakeTmuxServers Tmux { get; } = new();

    public FakeClaudeSessionRecords Records { get; } = new();

    public FakeFleetStates Fleet { get; } = new();

    public Dictionary<long, string> Sockets { get; } = [];

    public string? Late { get; private set; }

    public int? LatePid { get; private set; }

    public ReadSignal Stuck { get; } = new();

    /// <summary>The state source ('claude-records' or 'fleet-states') that answers with an error.</summary>
    public string? Broken { get; set; }

    /// <summary>How many times the unix sockets and each process's open files were read.</summary>
    public int SocketReads { get; private set; }

    public Dictionary<int, int> FileReads { get; } = [];

    /// <summary>Spends a part of the pass, on the fake clock, in every read of a process's open files.</summary>
    public Action<int>? OpeningFiles { get; set; }

    /// <summary>Every read about one process answers nothing, as a failed lsof or sysctl does on macOS.</summary>
    public bool Blind { get; set; }

    /// <summary>Makes reads of one source wait, for one process when <paramref name="pid"/> is given, after letting <paramref name="skip"/> of them through.</summary>
    public void Stick(string source, int? pid = null, int skip = 0)
    {
        _gate.Reset();
        (Late, LatePid, _skip) = (source, pid, skip);
    }

    public void Release()
    {
        Late = null;
        _gate.Set();
    }

    private void Wait(string source, int? pid = null)
    {
        if (string.Equals(source, Late, StringComparison.Ordinal) && (LatePid is null || LatePid == pid) && _skip-- <= 0)
        {
            Stuck.Increment();
            _ = _gate.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
        }
    }

    Result<IReadOnlyList<ProcessEntry>> IProcessTable.Read(CancellationToken cancellationToken) => Table.Read(cancellationToken);

    public IReadOnlyDictionary<string, string> Environment(int pid)
    {
        Wait("environment", pid);
        return Blind ? new Dictionary<string, string>(StringComparer.Ordinal) : Table.Environment(pid);
    }

    public string? Cwd(int pid)
    {
        Wait("cwd", pid);
        return Blind ? null : Table.Cwd(pid);
    }

    public IReadOnlyList<string> OpenFiles(int pid)
    {
        FileReads[pid] = FileReads.GetValueOrDefault(pid) + 1;
        OpeningFiles?.Invoke(pid);
        Wait("open-files", pid);
        return Blind ? [] : Table.OpenFiles(pid);
    }

    IReadOnlyDictionary<long, string> IUnixSockets.Read()
    {
        SocketReads++;
        Wait("unix-sockets");
        return new Dictionary<long, string>(Sockets);
    }

    Result<TmuxServerView> ITmuxServers.Read(string socket, CancellationToken cancellationToken)
    {
        Wait("tmux");
        return Tmux.Read(socket, cancellationToken);
    }

    Result<IReadOnlyList<ClaudeRecord>> IClaudeSessionRecords.Read(CancellationToken cancellationToken)
    {
        Wait("claude-records");
        return string.Equals(Broken, "claude-records", StringComparison.Ordinal) ? SindriErrors.SessionSourceFailed.With("claude-records-unreadable") : Records.Read(cancellationToken);
    }

    Result<IReadOnlyList<FleetStateFile>> IFleetStates.Read(CancellationToken cancellationToken)
    {
        Wait("fleet-states");
        return string.Equals(Broken, "fleet-states", StringComparison.Ordinal) ? SindriErrors.SessionSourceFailed.With("fleet-states-unreadable") : Fleet.Read(cancellationToken);
    }

    Result<IReadOnlyList<FleetStateFile>> IFleetStates.Read(IReadOnlyCollection<SessionRef> sessions, CancellationToken cancellationToken) => Fleet.Read(sessions, cancellationToken);

    int IFleetStates.Prune(IReadOnlyCollection<SessionRef> live, DateTimeOffset now) => 0;

    public void Dispose() => _gate.Dispose();
}
