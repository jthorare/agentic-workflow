using Aw.Kernel;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>A process table that reads the open files and directories of many processes at once, as the macOS one does. A read waits while <see cref="Hold"/> is on.</summary>
internal sealed class BatchTable : IProcessTable, IProcessBatch, IDisposable
{
    private readonly ManualResetEventSlim _gate = new(initialState: true);

    public FakeProcessTable Table { get; } = new();

    private FakeProcessBatch Answers => new(Table);

    public ReadSignal Files { get; } = new();

    /// <summary>The processes each read of open files asked about.</summary>
    public List<int[]> Asked { get; } = [];

    public int Single { get; private set; }

    /// <summary>lsof gives no output at all.</summary>
    public bool Silent { get; set; }

    /// <summary>The read of open files throws.</summary>
    public bool Broken { get; set; }

    public IProcessBatch Batch => this;

    public void Hold() => _gate.Reset();

    public void Release() => _gate.Set();

    public IReadOnlyDictionary<int, IReadOnlyList<string>>? OpenFiles(IReadOnlyCollection<int> pids, CancellationToken cancellationToken)
    {
        var answer = Silent ? null : Answers.OpenFiles(pids, cancellationToken);
        Asked.Add([.. pids]);
        Files.Increment();
        _ = _gate.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
        return Broken ? throw new InvalidOperationException("the read failed") : answer;
    }

    public IReadOnlyDictionary<int, string>? Cwds(IReadOnlyCollection<int> pids, CancellationToken cancellationToken) =>
        Answers.Cwds(pids, cancellationToken);

    public Result<IReadOnlyList<ProcessEntry>> Read(CancellationToken cancellationToken) => Table.Read(cancellationToken);

    public IReadOnlyDictionary<string, string> Environment(int pid) => Table.Environment(pid);

    public string? Cwd(int pid)
    {
        Single++;
        return Table.Cwd(pid);
    }

    public IReadOnlyList<string> OpenFiles(int pid)
    {
        Single++;
        return Table.OpenFiles(pid);
    }

    public void Dispose() => _gate.Dispose();
}
