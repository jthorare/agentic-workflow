using System.Globalization;
using System.Runtime.CompilerServices;
using Aw.Kernel;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Sessions;

/// <summary>
/// The sources of one pass, each read on its own task under its own deadline. A source that times out (the late row) or throws (the failed row) is one problem row and an empty answer for the rest of
/// the pass; one whose earlier read is still running is not started again (no pile-up) and is reported the same way. In place of the empty answer goes what the source
/// last answered, where <see cref="Answers"/> has one.
/// </summary>
internal sealed class SourcePass(Dictionary<string, Task> abandoned, Dictionary<string, LateRun> lateRuns, TimeSpan budget, List<SessionProblem> problems, TimeProvider time, CancellationToken shutdown)
{
    private const int Sources = 5;
    private static readonly TimeSpan _environmentFloor = TimeSpan.FromMilliseconds(250);
    private readonly Dictionary<string, TimeSpan> _spent = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _late = new(StringComparer.Ordinal);
    private readonly HashSet<string> _answered = new(StringComparer.Ordinal);
    private readonly HashSet<string> _recalled = new(StringComparer.Ordinal);
    private readonly HashSet<(string Source, int Pid)> _missed = [];

    /// <summary>What the sources answered in earlier passes.</summary>
    internal LastAnswers Answers { get; init; } = new();

    /// <summary>Reads one source (for one process, when <paramref name="pid"/> is given) under its own deadline; abandonment is keyed by source and pid, so one stuck pid blocks only itself.</summary>
    internal (SourceOutcome Outcome, T? Value) Run<T>(string name, int? pid, Func<CancellationToken, T> read, string? allowance = null)
    {
        var result = Attempt(name, pid, read, allowance ?? name);
        _ = (result.Outcome == SourceOutcome.TimedOut ? _late : _answered).Add(name);
        return result;
    }

    private (SourceOutcome Outcome, T? Value) Attempt<T>(string name, int? pid, Func<CancellationToken, T> read, string allowance)
    {
        shutdown.ThrowIfCancellationRequested();
        var key = pid is { } p ? string.Create(CultureInfo.InvariantCulture, $"{name}:{p}") : name;
        if (_failed.Contains(key) || (abandoned.TryGetValue(key, out var running) && !running.IsCompleted))
        {
            _ = _failed.Add(key);
            return (SourceOutcome.TimedOut, default);
        }

        _ = abandoned.Remove(key);
        var share = Share(name);
        var begun = time.GetTimestamp();
        var used = _spent.GetValueOrDefault(allowance);
        var remaining = Min(share, budget - used);   // every pid of one source together stays inside one budget
        if (remaining <= TimeSpan.Zero)
        {
            _ = _failed.Add(key);
            return (SourceOutcome.TimedOut, default);
        }

        var (task, cancel, answer, finished) = Race(read, remaining);
        _spent[allowance] = used + time.GetElapsedTime(begun);
        if (!finished)
        {
            abandoned[key] = task;   // left running: the read is cancelled, but one that ignores that is only waited for, never repeated
            _ = _failed.Add(key);
            cancel.Cancel();
            _ = task.ContinueWith(_ => cancel.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);   // registered after Cancel: nothing races it
            return (SourceOutcome.TimedOut, default);
        }

        cancel.Dispose();
        var (ok, value) = answer.Value;
        return ok ? (SourceOutcome.Done, value) : (SourceOutcome.Failed, default);
    }

    /// <summary>Starts the read and waits for it or for the injected clock's deadline, whichever comes first. The deadline timer exists before the read starts, so a test that sees the read begin can make it late.</summary>
    private (Task Task, CancellationTokenSource Cancel, StrongBox<(bool Ok, T? Value)> Answer, bool Finished) Race<T>(Func<CancellationToken, T> read, TimeSpan remaining)
    {
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        var answer = new StrongBox<(bool Ok, T? Value)>();
        var (task, finished) = Wait(remaining, () => Task.Run(() => answer.Value = Try(read, cancel.Token), CancellationToken.None));
        return (task, cancel, answer, finished);
    }

    /// <summary>Begins (or goes on with) a read that may outlive the pass, and waits for the source's share of it.</summary>
    internal bool Finishes(string name, Func<Task> begin) => Wait(Share(name), begin).Finished;

    private (Task Task, bool Finished) Wait(TimeSpan remaining, Func<Task> begin)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        var timer = Task.Delay(remaining, time, deadline.Token);
        var task = begin();
        try
        {
            _ = Task.WaitAny([task, timer], shutdown);
        }
        finally
        {
            deadline.Cancel();
        }

        return (task, task.IsCompleted);
    }

    /// <summary>The processes table gets the whole budget; the others a fifth; an environment read at least 250 ms (never more than the budget), so a loaded box doesn't turn healthy pids unknown.</summary>
    private TimeSpan Share(string name) => name switch
    {
        "processes" => budget,
        "environment" => Min(budget, Max(budget / Sources, _environmentFloor)),
        _ => budget / Sources,
    };

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    internal IReadOnlyList<T> List<T>(string name, Func<CancellationToken, Result<IReadOnlyList<T>>> read)
    {
        var (outcome, result) = Run(name, pid: null, read);
        if (outcome == SourceOutcome.Done && result is { IsSuccess: true } ok)
        {
            Answers.Keep(name, pid: null, ok.Value);
            return ok.Value;
        }

        Note(name, outcome == SourceOutcome.Done ? SourceOutcome.Failed : outcome);   // an answer that is an error is a failed read, not a late one
        _ = _recalled.Add(name);
        return Answers.Find<IReadOnlyList<T>>(name, pid: null) ?? [];
    }

    /// <summary>Whether this pass's <see cref="List"/> of the source is not this pass's answer: late or failed, so what it holds was read earlier.</summary>
    internal bool Recalled(string name) => _recalled.Contains(name);

    /// <summary>A read for one process. <paramref name="allowance"/> names a part of the pass budget of its own, so that the same source's other reads can't use it up.</summary>
    internal T Value<T>(string name, int pid, Func<CancellationToken, T> read, T fallback, string? allowance = null)
    {
        var (outcome, value) = Run(name, pid, read, allowance);
        if (outcome == SourceOutcome.Done)
        {
            return Keep(name, pid, value ?? fallback);   // a source that answers "nothing" (no cwd) is not a problem
        }

        Note(name, outcome);
        Miss(name, pid);
        return Answers.Find<T>(name, pid) ?? fallback;
    }

    /// <summary>Records that this pass got no answer about one process.</summary>
    internal void Miss(string name, int pid) => _ = _missed.Add((name, pid));

    /// <summary>Whether this pass asked about the process and got no answer.</summary>
    internal bool Missed(string name, int pid) => _missed.Contains((name, pid));

    /// <summary>Counts a source as read in this pass.</summary>
    internal void Answered(string name) => _ = _answered.Add(name);

    /// <summary>
    /// Keeps an answer about one process and returns what holds. An empty one does not replace a kept one: macOS answers a failed lsof or sysctl with nothing, and a
    /// running process has a directory, open files and an environment.
    /// </summary>
    internal T Keep<T>(string name, int pid, T answer)
    {
        if (answer is null or System.Collections.ICollection { Count: 0 } && Answers.Find<T>(name, pid) is { } kept)
        {
            return kept;
        }

        Answers.Keep(name, pid, answer);
        return answer;
    }

    /// <summary>A source read once for the whole pass (no pid): its answer, or what it answered last (else <paramref name="fallback"/>) with a problem row when it fails or runs late.</summary>
    internal T Value<T>(string name, Func<CancellationToken, T> read, T fallback)
    {
        var (outcome, value) = Run(name, pid: null, read);
        if (outcome == SourceOutcome.Done)
        {
            var answer = value ?? fallback;
            Answers.Keep(name, pid: null, answer);
            return answer;
        }

        Note(name, outcome);
        return Answers.Find<T>(name, pid: null) ?? fallback;
    }

    internal static (bool Ok, T? Value) Try<T>(Func<CancellationToken, T> read, CancellationToken cancellationToken)
    {
        try
        {
            return (true, read(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return (false, default);   // the pass gave up on it or the host is stopping
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return (false, default);   // reported as the source's problem row; the message never leaves this method
        }
    }

    /// <summary>
    /// The source's one problem row of this pass. A read that ran past its share (<see cref="SourceOutcome.TimedOut"/>) is the late row, which is listed and is no
    /// health problem (#4603: slow is not broken); any other outcome is the failed row, and it replaces a late row of the same source.
    /// </summary>
    internal void Note(string name, SourceOutcome outcome)
    {
        var late = outcome == SourceOutcome.TimedOut;
        var at = problems.FindIndex(p => string.Equals(p.Source, name, StringComparison.Ordinal));
        if (at < 0)
        {
            problems.Add(late ? SessionProblems.Late(name) : SessionProblems.Source(name));
        }
        else if (!late && problems[at].IsOverrun)
        {
            problems[at] = SessionProblems.Source(name);
        }
    }

    /// <summary>Counts a source as late in this pass although its read returned in time: the answer was that it is too slow.</summary>
    internal void Overran(string name)
    {
        _ = _late.Add(name);
        Note(name, SourceOutcome.TimedOut);
    }

    /// <summary>
    /// Counts this pass for the sources that ran. A source late again adds one to its run; from <see cref="SessionProblems.LateAfter"/> in a row its late row becomes a
    /// health problem that says since when (#4649). A source that answered (or failed, which is a health problem already) and was not late starts its count again.
    /// </summary>
    internal void Settle()
    {
        var now = time.GetUtcNow();
        foreach (var name in _late)
        {
            var run = lateRuns.TryGetValue(name, out var known) ? known : new LateRun(0, now);
            lateRuns[name] = run with { Passes = run.Passes + 1 };
            var at = problems.FindIndex(p => p.IsOverrun && string.Equals(p.Source, name, StringComparison.Ordinal));   // Note keeps one row per source, so the first match is the only one
            if (at >= 0 && run.Passes + 1 >= SessionProblems.LateAfter)
            {
                problems[at] = SessionProblems.LateSince(name, run.Since);
            }
        }

        foreach (var name in _answered.Where(n => !_late.Contains(n)))
        {
            _ = lateRuns.Remove(name);
        }
    }
}
