using Aw.Sindri.Core.Sessions;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>What every <see cref="IProcessBatch"/> keeps: each process gets its own answer, and one that is gone gets no entry and takes nothing from the others.</summary>
public abstract class ProcessBatchContract
{
    /// <summary>A process with <see cref="Folder"/> as its directory and <see cref="File"/> open.</summary>
    protected const int First = 100;

    /// <summary>A process with <see cref="OtherFolder"/> as its directory and <see cref="OtherFile"/> open.</summary>
    protected const int Second = 200;

    /// <summary>The first process's directory.</summary>
    protected const string Folder = "/w/a";

    /// <summary>The second process's directory.</summary>
    protected const string OtherFolder = "/w/b";

    /// <summary>The first process's open file.</summary>
    protected const string File = "/h/a.jsonl";

    /// <summary>The second process's open file.</summary>
    protected const string OtherFile = "/h/b.jsonl";

    private const int Gone = 300;

    /// <summary>A batch over exactly the two processes.</summary>
    /// <returns>The batch.</returns>
    protected abstract IProcessBatch Create();

    [Fact]
    public void Each_process_gets_its_own_directory_and_one_that_is_gone_gets_none()
    {
        var directories = Create().Cwds([First, Gone, Second], CancellationToken.None) ?? new Dictionary<int, string>();

        Expect.Sequence([(First, Folder), (Second, OtherFolder)], directories.Select(static d => (d.Key, d.Value)).Order());
    }

    [Fact]
    public void Each_process_gets_its_own_open_files_and_one_that_is_gone_gets_none()
    {
        var files = Create().OpenFiles([First, Gone, Second], CancellationToken.None) ?? new Dictionary<int, IReadOnlyList<string>>();

        Expect.Sequence([(First, File), (Second, OtherFile)], files.SelectMany(static f => f.Value.Select(v => (f.Key, v))).Order());
        Expect.True(!files.ContainsKey(Gone));
    }
}
