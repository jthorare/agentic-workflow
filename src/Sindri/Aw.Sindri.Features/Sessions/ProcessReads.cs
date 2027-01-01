using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Sessions;

/// <summary>
/// The agents' open files, working directories and environments in one pass. A table that reads the files and directories of many
/// processes at once (macOS) is asked once for all of them; any other is asked for each. A read of all of them that outlasts its share goes on, and the next pass takes its answer.
/// </summary>
internal sealed class ProcessReads(SourcePass pass, IProcessTable processes, BatchReads batches)
{
    internal const string Files = "open-files";
    private const string Directory = "cwd";
    private static readonly IReadOnlyDictionary<string, string> _noEnvironment = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Asks about all of them at once, where the table can.</summary>
    /// <param name="files">The processes whose open files are needed.</param>
    /// <param name="directories">The processes whose working directory is needed.</param>
    /// <param name="shutdown">Ends the reads with the host.</param>
    internal void Ask(IReadOnlyCollection<int> files, IReadOnlyCollection<int> directories, CancellationToken shutdown)
    {
        if (processes.Batch is { } batch)
        {
            Read(Files, files, batch.OpenFiles, shutdown);
            Read(Directory, directories, batch.Cwds, shutdown);
        }
    }

    internal IReadOnlyList<string> OpenFiles(int pid) =>
        processes.Batch is null ? pass.Value(Files, pid, _ => processes.OpenFiles(pid), []) : pass.Answers.Find<IReadOnlyList<string>>(Files, pid) ?? [];

    internal IReadOnlyDictionary<string, string> Environment(int pid) => pass.Value("environment", pid, _ => processes.Environment(pid), _noEnvironment);

    internal string? Cwd(int pid) =>
        processes.Batch is null ? pass.Value(Directory, pid, _ => processes.Cwd(pid), fallback: null) : pass.Answers.Find<string>(Directory, pid);

    private void Read<T>(string name, IReadOnlyCollection<int> pids, Func<IReadOnlyCollection<int>, CancellationToken, IReadOnlyDictionary<int, T>?> read, CancellationToken shutdown)
    {
        if (pids.Count == 0)
        {
            batches.Forget(name);   // nobody waits for it, and a later pass must not take an answer from long ago
            return;
        }

        var missing = batches.Find(name) is { } earlier ? Take<T>(name, pids, () => earlier.Task) : pids;
        if (missing.Count > 0 && batches.Find(name) is null)
        {
            // why all of them and not only the missing: the next pass may have to live on this answer
            var asked = pids.Select(p => (Pid: p, Start: pass.Answers.StartOf(p))).Where(static p => p.Start is not null).ToDictionary(static p => p.Pid, static p => p.Start ?? 0);
            missing = Take<T>(name, missing, () => batches.Begin(name, asked, read, shutdown));
        }

        if (missing.Count == 0)
        {
            pass.Answered(name);
            return;
        }

        foreach (var pid in missing)
        {
            pass.Miss(name, pid);
        }

        pass.Overran(name);
    }

    /// <summary>Waits for a read and keeps what it says.</summary>
    /// <returns>The processes among <paramref name="pids"/> that it did not answer for.</returns>
    private IReadOnlyCollection<int> Take<T>(string name, IReadOnlyCollection<int> pids, Func<Task> begin)
    {
        if (!pass.Finishes(name, begin) || batches.Find(name) is not { } done)
        {
            return pids;
        }

        batches.Forget(name);
        if (!done.Answer.Value.Ok)
        {
            pass.Note(name, SourceOutcome.Failed);   // it threw: broken, not slow
        }

        if (done.Answer.Value.Value is not IReadOnlyDictionary<int, T> answers)
        {
            return pids;
        }

        var same = done.Asked.Where(a => pass.Answers.StartOf(a.Key) == a.Value).Select(static a => a.Key).ToHashSet();   // a reused pid is another process
        foreach (var pid in same)
        {
            if (answers.TryGetValue(pid, out var answer))
            {
                _ = pass.Keep(name, pid, answer);
            }
        }

        return [.. pids.Where(p => !same.Contains(p))];
    }
}
