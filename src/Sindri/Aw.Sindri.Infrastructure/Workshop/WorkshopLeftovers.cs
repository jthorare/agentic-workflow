using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The runs that still have processes: those an earlier Sindri had open when it crashed, and those whose end was given up. What is shown of them comes from the live processes: found by the run's mark, or by their id together with their start time.</summary>
/// <param name="parts">What the runs work with.</param>
internal sealed class WorkshopLeftovers(WorkshopRunParts parts)
{
    private const string Crashed = "Sindri itself ended while the app ran";
    internal const string Still = "Sindri couldn't end everything it started";

    private readonly Lock _gate = new();
    private readonly Dictionary<string, WorkshopRun> _runs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorkshopRun> _onceGone = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorkshopRunRecord> _open = new(StringComparer.Ordinal);

    /// <summary>Takes over a run whose end was given up.</summary>
    /// <param name="record">What was written down of it.</param>
    /// <param name="run">The run as it is shown once its last process is gone.</param>
    internal void Take(WorkshopRunRecord record, WorkshopRun run)
    {
        lock (_gate)
        {
            _onceGone[record.Id] = run;
            GiveUp(record);
        }
    }

    /// <summary>Reads the records and ends what is left of their runs.</summary>
    /// <returns>How many are still not ended.</returns>
    internal async Task<int> Recover()
    {
        var records = parts.Records.Read();
        foreach (var record in records)
        {
            lock (_gate)
            {
                _open[record.Id] = record;
                _onceGone[record.Id] = new WorkshopRun(WorkshopRunId.From(record.Id), record.Repo, record.Worktree, WorkshopRunState.Crashed, Crashed, Url: null, record.StartedAt, EndedAt: null, []);
                _runs[record.Id] = _onceGone[record.Id] with { State = WorkshopRunState.Stopping, Detail = Crashed + ", and what it left is being ended" };
            }
        }

        var ended = await Task.WhenAll(records.Select(End)).ConfigureAwait(false);
        return ended.Count(static e => !e);
    }

    /// <summary>The runs whose checkout is known.</summary>
    /// <returns>The runs.</returns>
    internal IReadOnlyList<WorkshopRun> List()
    {
        foreach (var record in Open().Where(r => Find(r.Id)?.State == WorkshopRunState.StillRunning))   // one that is being ended says so itself
        {
            if (parts.Processes.Read(record.Id) is { } all && WorkshopFamily.Of(all, Recorded(record), Environment.ProcessId).Count == 0)
            {
                Ended(record);
            }
        }

        lock (_gate)
        {
            return [.. _runs.Values.Where(static r => r.Worktree.Length > 0)];
        }
    }

    /// <summary>Tries again to end a run.</summary>
    /// <param name="id">Its id.</param>
    /// <returns>The run as it is then, or null for an unknown id.</returns>
    internal async Task<WorkshopRun?> Stop(string id)
    {
        if (Open().FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.Ordinal)) is { } record)
        {
            _ = await End(record).ConfigureAwait(false);
        }

        return Find(id);
    }

    /// <summary>One of the left runs as it was last seen, also one whose checkout isn't known.</summary>
    /// <param name="id">Its id.</param>
    /// <returns>The run, or null for an unknown id.</returns>
    internal WorkshopRun? Find(string id)
    {
        lock (_gate)
        {
            return _runs.GetValueOrDefault(id);
        }
    }

    /// <summary>Forgets the ended runs of a checkout, because a newer one begins there.</summary>
    /// <param name="worktree">The checkout.</param>
    internal void Forget(string worktree)
    {
        lock (_gate)
        {
            foreach (var run in _runs.Values.Where(r => r.EndedAt is not null && string.Equals(r.Worktree, worktree, StringComparison.Ordinal)).ToList())
            {
                _ = _runs.Remove(run.Id.Value);
                _ = _onceGone.Remove(run.Id.Value);
            }
        }
    }

    /// <summary>The run of a checkout that still has processes, as it was last seen.</summary>
    /// <param name="worktree">The checkout.</param>
    /// <returns>The run, or null.</returns>
    internal WorkshopRun? In(string worktree)
    {
        lock (_gate)
        {
            return _runs.Values.FirstOrDefault(r => r.EndedAt is null && string.Equals(r.Worktree, worktree, StringComparison.Ordinal));
        }
    }

    // Under the gate. The processes that were found on the way are kept, or one without a mark would count as gone.
    private void GiveUp(WorkshopRunRecord record)
    {
        if (_onceGone.TryGetValue(record.Id, out var run))
        {
            _open[record.Id] = record;
            _runs[record.Id] = Left(run);
            Keep(record);
        }
    }

    // The next Sindri needs the processes too. Without them on disk it still has the older record.
    private void Keep(WorkshopRunRecord record)
    {
        try
        {
            parts.Records.Write(record);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // this Sindri still knows them
        }
    }

    private static WorkshopRun Left(WorkshopRun run) => run with { State = WorkshopRunState.StillRunning, Detail = string.Join("; ", new[] { run.Detail, Still }.OfType<string>()), Url = null, EndedAt = null };

    private IReadOnlyList<WorkshopRunRecord> Open()
    {
        lock (_gate)
        {
            return [.. _open.Values];
        }
    }

    // why: after another start of the computer the recorded ids belong to other programs; the mark alone is still safe to look for
    private IReadOnlyList<WorkshopRunProcess> Recorded(WorkshopRunRecord record) => string.Equals(record.Boot, parts.Processes.Boot, StringComparison.Ordinal) ? record.Processes : [];

    private async Task<bool> End(WorkshopRunRecord record)
    {
        lock (_gate)
        {
            if (!_open.ContainsKey(record.Id))
            {
                return true;   // a look at the list has just seen that nothing is left
            }

            _runs[record.Id] = _runs[record.Id] with { State = WorkshopRunState.Stopping };
        }

        var known = Recorded(record).ToHashSet();
        var gone = await new WorkshopEnding(parts.Processes, parts.Limits, parts.Clock).End(record.Id, known).ConfigureAwait(false);
        if (gone)
        {
            Ended(record);
        }
        else
        {
            lock (_gate)
            {
                GiveUp(record with { Boot = parts.Processes.Boot, Processes = [.. known] });
            }
        }

        return gone;
    }

    private void Ended(WorkshopRunRecord record)
    {
        lock (_gate)
        {
            if (!_open.Remove(record.Id))
            {
                return;
            }

            _runs[record.Id] = _onceGone[record.Id] with { EndedAt = parts.Clock.GetUtcNow() };
        }

        parts.Records.Forget(record.Id);
    }
}
