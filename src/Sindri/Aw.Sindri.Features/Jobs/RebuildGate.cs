using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Jobs;

/// <summary>
/// One process-wide turn for costly builds. The scheduler returns before the job does, so the worker holds the turn.
/// A job that has to wait says which job holds the turn (#4977). A map job that finds a map job holding the turn shares it instead of waiting here:
/// the map build gate of the context engine already runs one map build at a time, names the job a build waits for, and lets the waiting build reuse the draft the first one saved.
/// </summary>
internal sealed class RebuildGate(TimeProvider clock, Func<bool> underPressure)
{
    private readonly Lock _lock = new();
    private readonly List<Holder> _holders = [];
    private readonly HashSet<JobId> _waiting = [];
    private TaskCompletionSource _left = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal static bool HighMemoryLoad()
    {
        var info = GC.GetGCMemoryInfo();
        return info.HighMemoryLoadThresholdBytes > 0 && info.MemoryLoadBytes >= info.HighMemoryLoadThresholdBytes;
    }

    /// <summary>Whether <paramref name="job"/> only waits for a code index job to leave the turn (issue 6321).</summary>
    internal bool WaitsForCodeIndex(JobId job)
    {
        lock (_lock)
        {
            return _waiting.Contains(job) && _holders is [var first, ..] && (string.Equals(first.Work, IndexBuild, StringComparison.Ordinal) || string.Equals(first.Work, CodeIndexEmbedding, StringComparison.Ordinal));
        }
    }

    internal async ValueTask<IDisposable?> Enter(JobKind kind, JobId job, bool automatic, Action<string> report, CancellationToken cancellationToken)
    {
        if (Work(kind) is not { } work)
        {
            return null;
        }

        var entrant = new Holder(job, work);
        await Wait(entrant, report, cancellationToken).ConfigureAwait(false);
        var lease = new Lease(this, entrant);
        try
        {
            // The runtime samples load at GC time. Bound the wait so a stale sample cannot stop maintenance forever.
            for (var attempt = 0; automatic && attempt < 10 && underPressure(); attempt++)
            {
                report("high memory load, deferring rebuild for 30 seconds");
                await Task.Delay(TimeSpan.FromSeconds(30), clock, cancellationToken).ConfigureAwait(false);
            }

            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    // Returns once the entrant holds the turn; until then the job counts as waiting.
    private async ValueTask Wait(Holder entrant, Action<string> report, CancellationToken cancellationToken)
    {
        Holder? told = null;
        try
        {
            while (Take(entrant) is { } ahead)
            {
                // why: said once per holder, so a job that waits through two turns names each job it waited for
                if (told != ahead.Holder)
                {
                    report($"waiting for the {ahead.Holder.Work} of job {ahead.Holder.Job.Value}");
                    told = ahead.Holder;
                }

                await ahead.Left.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            lock (_lock)
            {
                _ = _waiting.Remove(entrant.Job);
            }
        }
    }

    // What the job's work is called in a waiting job's line; null for a kind that takes no turn. The map wording is the map build gate's own.
    private static string? Work(JobKind kind) => kind.Value switch
    {
        "RefreshContextMap" or "BuildContextMap" => MapBuild,
        "BuildCodeIndex" => IndexBuild,
        "ScanContextConcepts" => "concept scan",
        "EmbedCodeIndex" => CodeIndexEmbedding,
        _ => null,
    };

    private const string MapBuild = "map build";
    private const string IndexBuild = "index build";
    private const string CodeIndexEmbedding = "code index embedding";

    // Takes the turn (null) when it is free or when map jobs hold it and the entrant is a map job; otherwise the first holder and the task that ends when a holder leaves.
    private (Holder Holder, Task Left)? Take(Holder entrant)
    {
        lock (_lock)
        {
            if (_holders.Count == 0 || (entrant.Work == MapBuild && _holders[0].Work == MapBuild))
            {
                _holders.Add(entrant);
                return null;
            }

            _ = _waiting.Add(entrant.Job);
            return (_holders[0], _left.Task);
        }
    }

    private void Leave(Holder holder)
    {
        TaskCompletionSource left;
        lock (_lock)
        {
            _ = _holders.Remove(holder);
            (left, _left) = (_left, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        }

        left.SetResult();
    }

    // A class, so two turns of one job are two holders and a lease removes only its own.
    private sealed class Holder(JobId job, string work)
    {
        public JobId Job { get; } = job;

        public string Work { get; } = work;
    }

    private sealed class Lease(RebuildGate gate, Holder holder) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                gate.Leave(holder);
            }
        }
    }
}
