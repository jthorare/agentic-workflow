using System.Security.Cryptography;
using Aw.Kernel;
using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure;

/// <summary><see cref="IWorkshopRunner"/>: one open run a worktree, in this process. An ended run stays readable until the next one of its worktree.</summary>
/// <param name="parts">What the runs work with.</param>
internal sealed class WorkshopRunner(WorkshopRunParts parts) : IWorkshopRunner, IWorkshopXraySource, IWorkshopFrontDoor, IDisposable
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, WorkshopLiveRun> _runs = new(StringComparer.Ordinal);
    private readonly WorkshopLeftovers _left = new(parts);
    private bool _stopping;

    public Result<WorkshopRun> Start(ApprovedWorkshop approved)
    {
        ArgumentNullException.ThrowIfNull(approved);
        var worktree = approved.Target.Worktree;
        _ = _left.List();   // looks which left runs are gone by now, before the gate because it reads the processes
        lock (_gate)
        {
            if (_stopping)
            {
                return WorkshopErrors.WorkshopNotStarted.With("Sindri is stopping");
            }

            var before = _runs.GetValueOrDefault(worktree);
            if (before is { Ended.IsCompleted: false })
            {
                return WorkshopErrors.WorkshopAlreadyRuns.With($"the app of this worktree already runs (fix: sindri workshop stop {before.Id})");
            }

            if (_left.In(worktree) is { } left)
            {
                return WorkshopErrors.WorkshopAlreadyRuns.With(
                    "an earlier run of this worktree is still running, because " +
                    $"{WorkshopLeftovers.Still} (fix: sindri workshop stop {left.Id.Value})");
            }

            return Begin(approved, before);
        }
    }

    public IReadOnlyList<WorkshopRun> List() => [.. All().Select(static r => r.Show()).Concat(_left.List()).DistinctBy(static r => r.Id).OrderBy(static r => r.StartedAt)];

    public WorkshopRunTelemetry? ReadTelemetry(WorkshopRunId id) =>
        All().FirstOrDefault(r => string.Equals(r.Id, id.Value, StringComparison.Ordinal))?.ReadTelemetry();

    public WorkshopFrontDoor? ReadFrontDoor(WorkshopRunId id) =>
        All().FirstOrDefault(r => string.Equals(r.Id, id.Value, StringComparison.Ordinal))?.ReadFrontDoor();

    public async ValueTask<Result<WorkshopRun>> Stop(WorkshopRunId id, CancellationToken cancellationToken)
    {
        if (All().FirstOrDefault(r => string.Equals(r.Id, id.Value, StringComparison.Ordinal)) is not { } run)
        {
            return await _left.Stop(id.Value).WaitAsync(cancellationToken).ConfigureAwait(false) is { } left
                ? left
                : WorkshopErrors.WorkshopRunUnknown.With("Sindri knows no such run since it started (sindri workshop status)");
        }

        run.Stop();
        await run.Ended.WaitAsync(cancellationToken).ConfigureAwait(false);
        return _left.Find(run.Id) ?? run.Show();
    }

    public async ValueTask StopAll(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _stopping = true;
        }

        var runs = All();
        foreach (var run in runs)
        {
            run.Stop("Sindri stopped");
        }

        await Task.WhenAll(runs.Select(static r => r.Ended)).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<int> Recover(CancellationToken cancellationToken) => await _left.Recover().WaitAsync(cancellationToken).ConfigureAwait(false);

    public void Dispose()
    {
        lock (_gate)
        {
            _stopping = true;
            foreach (var run in _runs.Values)
            {
                run.Dispose();
            }

            _runs.Clear();
        }
    }

    private Result<WorkshopRun> Begin(ApprovedWorkshop approved, WorkshopLiveRun? before)
    {
        try
        {
            var run = new WorkshopLiveRun(parts, _left, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), approved);
            _runs[approved.Target.Worktree] = run;
            _left.Forget(approved.Target.Worktree);
            before?.Dispose();
            run.Begin();
            return run.Show();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return WorkshopErrors.WorkshopNotStarted.With("the run can't be written down, so nothing was started: " + e.Message);
        }
        catch (InvalidOperationException e)
        {
            return WorkshopErrors.WorkshopNotStarted.With("no free port for the app, so nothing was started: " + e.Message);
        }
    }

    // without the runs whose end was given up: those are left ones by then
    private IReadOnlyList<WorkshopLiveRun> All()
    {
        lock (_gate)
        {
            return [.. _runs.Values.Where(static r => !r.GivenUp)];
        }
    }
}
