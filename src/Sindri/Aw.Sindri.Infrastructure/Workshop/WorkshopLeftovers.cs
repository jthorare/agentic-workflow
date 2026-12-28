using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The runs an earlier Sindri had open when it crashed. What is shown of them comes from the live processes: found by the run's mark, or by their id together with their start time.</summary>
/// <param name="parts">What the runs work with.</param>
internal sealed class WorkshopLeftovers(WorkshopRunParts parts)
{
    private const string Crashed = "Sindri itself ended while the app ran";

    private readonly Lock _gate = new();
    private readonly Dictionary<string, WorkshopRun> _runs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WorkshopRunRecord> _open = new(StringComparer.Ordinal);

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
                _runs[record.Id] = new WorkshopRun(WorkshopRunId.From(record.Id), record.Repo, record.Worktree, WorkshopRunState.Stopping, Crashed + ", and what it left is being ended", Url: null, record.StartedAt, EndedAt: null, []);
            }
        }

        var ended = await Task.WhenAll(records.Select(End)).ConfigureAwait(false);
        return ended.Count(static e => !e);
    }

    /// <summary>The runs whose checkout is known.</summary>
    /// <returns>The runs.</returns>
    internal IReadOnlyList<WorkshopRun> List()
    {
        foreach (var record in Open())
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

        return List().FirstOrDefault(r => string.Equals(r.Id.Value, id, StringComparison.Ordinal));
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
            }
        }
    }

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
        var gone = await new WorkshopEnding(parts.Processes, parts.Limits, parts.Clock).End(record.Id, Recorded(record)).ConfigureAwait(false);
        if (gone)
        {
            Ended(record);
        }
        else
        {
            lock (_gate)
            {
                _runs[record.Id] = _runs[record.Id] with { Detail = Crashed + ", and some of its processes are still there" };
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

            _runs[record.Id] = _runs[record.Id] with { State = WorkshopRunState.Crashed, Detail = Crashed, EndedAt = parts.Clock.GetUtcNow() };
        }

        parts.Records.Forget(record.Id);
    }
}
