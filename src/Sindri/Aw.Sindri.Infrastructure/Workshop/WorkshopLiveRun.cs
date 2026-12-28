using System.Diagnostics;
using System.Globalization;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// One run: it starts the steps in order, waits until each is done or ready, and then until something ends it. What ends it first is why it ended: a person's stop, a step that failed, or a server that
/// ended by itself. After that, and only then, it ends every process it started; no step starts any more by then.
/// </summary>
internal sealed class WorkshopLiveRun : IDisposable
{
    private static readonly TimeSpan _lastLines = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _askAgain = TimeSpan.FromMilliseconds(250);

    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _over = new();
    private readonly WorkshopRunParts _parts;
    private readonly WorkshopTarget _target;
    private readonly WorkshopMask _mask;
    private readonly IReadOnlyList<WorkshopLiveStep> _steps;
    private readonly WorkshopPortHolders _holders;
    private WorkshopRunRecord _record;
    private WorkshopRunState _state = WorkshopRunState.Starting;
    private WorkshopRunState? _cause;
    private string? _detail;
    private DateTimeOffset? _endedAt;

    /// <summary>Writes the run down and takes its ports; nothing runs yet.</summary>
    /// <param name="parts">What it works with.</param>
    /// <param name="id">Its id.</param>
    /// <param name="approved">The checkout and the steps a person approved.</param>
    /// <exception cref="IOException">The record can't be written, so nothing may start.</exception>
    internal WorkshopLiveRun(WorkshopRunParts parts, string id, ApprovedWorkshop approved)
    {
        _parts = parts;
        _target = approved.Target;
        _holders = new WorkshopPortHolders(parts.Processes);
        _mask = new WorkshopMask(parts.Scrubber);
        _record = new WorkshopRunRecord(id, parts.Processes.Boot, _target.Repo, _target.Worktree, parts.Clock.GetUtcNow(), []);
        parts.Records.Write(_record);
        _steps = [.. approved.Plan.Steps.Select(s => new WorkshopLiveStep(s, s.Kind == WorkshopStepKind.Server ? parts.Ports.Take() : null))];
    }

    /// <summary>Gets when the run and all it started have ended.</summary>
    internal Task Ended { get; private set; } = Task.CompletedTask;

    /// <summary>Gets its id.</summary>
    internal string Id => _record.Id;

    /// <summary>Starts the first step and goes on by itself.</summary>
    internal void Begin() => Ended = Task.Run(Drive, CancellationToken.None);

    /// <summary>Ends the run because someone asked for it.</summary>
    /// <param name="why">The reason to show, or null.</param>
    internal void Stop(string? why = null) => Close(WorkshopRunState.Stopped, why);

    /// <summary>The run as it may be shown.</summary>
    /// <returns>The run.</returns>
    internal WorkshopRun Show()
    {
        lock (_gate)
        {
            var page = _state == WorkshopRunState.Ready ? _steps.FirstOrDefault(static s => s.Step.Open)?.Port : null;
            return new WorkshopRun(WorkshopRunId.From(_record.Id), _target.Repo, _target.Worktree, _state, _detail is null ? null : _mask.Show(_detail), page is { } port ? WorkshopAnswers.Address(port, "/").AbsoluteUri : null,
                _record.StartedAt, _endedAt, [.. _steps.Select(s => s.Show(_mask))]);
        }
    }

    public void Dispose()
    {
        _over.Dispose();
        foreach (var step in _steps)
        {
            step.Dispose();
        }
    }

    private async Task Drive()
    {
        try
        {
            foreach (var step in _steps)
            {
                await Run(step).ConfigureAwait(false);
            }

            Set(() => _state = _cause is null ? WorkshopRunState.Ready : _state);
            await Task.Delay(Timeout.InfiniteTimeSpan, _parts.Clock, _over.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_over.IsCancellationRequested)
        {
            // Close said why
        }
        catch (Exception e)   // boundary: whatever broke, the processes that run are ended below
        {
            Close(WorkshopRunState.Failed, "Sindri couldn't go on with the run: " + e.Message);
        }

        await End().ConfigureAwait(false);
    }

    private async Task Run(WorkshopLiveStep step)
    {
        _over.Token.ThrowIfCancellationRequested();
        if (Start(step) is { } problem)
        {
            Fail(step, problem);
        }
        else if (step.Step.Kind == WorkshopStepKind.Command)
        {
            await Finish(step).ConfigureAwait(false);
        }
        else
        {
            _ = Watch(step);
            await Answer(step).ConfigureAwait(false);
        }

        _over.Token.ThrowIfCancellationRequested();
    }

    private string? Start(WorkshopLiveStep step)
    {
        if (WorkshopLauncher.Folder(_target.Worktree, step.Step) is not { } folder)
        {
            return "its folder leads out of the repo";
        }

        var settings = WorkshopSettings.Of(_target.Worktree, step.Step);
        if (settings.IsError)
        {
            return settings.Error.Message;
        }

        _mask.Hide(settings.Value.Values);

        if (step.Port is { } own)
        {
            _parts.Ports.Open(own);
            if (_holders.Before(own) is { } taken)
            {
                return taken;
            }
        }

        var ports = _steps.Where(static s => s.Port is not null).ToDictionary(static s => s.Step.Name, static s => s.Port ?? 0, StringComparer.Ordinal);
        var (process, problem) = WorkshopLauncher.Start(step.Step.Words(ports), folder, WorkshopEnvironment.Of(_parts.Environment, settings.Value, step.Port, _record.Id));
        if (process is null)
        {
            return problem;
        }

        step.Attach(process);
        Set(() => step.State = WorkshopStepState.Running);
        if (_parts.Processes.Started(process.Id) is { } started)
        {
            _record = _record with { Processes = [.. _record.Processes, new WorkshopRunProcess(process.Id, started)] };
            _parts.Records.Write(_record);
        }

        return null;
    }

    private async Task Finish(WorkshopLiveStep step)
    {
        try
        {
            var code = await Exit(step).WaitAsync(_parts.Limits.Command, _parts.Clock, _over.Token).ConfigureAwait(false);
            if (code == 0)
            {
                Set(() => (step.State, step.ExitCode) = (WorkshopStepState.Done, 0));
            }
            else
            {
                Fail(step, string.Create(CultureInfo.InvariantCulture, $"it ended with {code}"), code);
            }
        }
        catch (TimeoutException)
        {
            Fail(step, string.Create(CultureInfo.InvariantCulture, $"it wasn't done after {_parts.Limits.Command.TotalMinutes:0} minutes"));
        }
    }

    private async Task Answer(WorkshopLiveStep step)
    {
        var (port, path) = (step.Port ?? 0, step.Step.Ready ?? "/");
        var began = _parts.Clock.GetTimestamp();
        while (true)
        {
            var answers = await WorkshopAnswers.Ready(port, path, _over.Token).ConfigureAwait(false);
            var view = Listening(port);   // after the answer, so an answer counts only from the server itself
            if (view.Problem is { } wrong)
            {
                Fail(step, wrong);
                return;
            }

            if (answers && view.Own)
            {
                Set(() => step.State = step.State == WorkshopStepState.Running ? WorkshopStepState.Ready : step.State);
                return;
            }

            if (_parts.Clock.GetElapsedTime(began) >= _parts.Limits.Ready)
            {
                Fail(step, string.Create(CultureInfo.InvariantCulture, $"{path} didn't answer on port {port} in {_parts.Limits.Ready.TotalMinutes:0.#} minutes{(answers ? WorkshopPortView.NotOwn : string.Empty)}"));
                return;
            }

            await Task.Delay(_askAgain, _parts.Clock, _over.Token).ConfigureAwait(false);
        }
    }

    private WorkshopPortView Listening(int port)
    {
        var view = _holders.After(port, _record.Id, _record.Processes);
        return view.Own && WorkshopAnswers.Exposed(port) ? view with { Problem = "it listens for other computers too, not only for this one (fix: let it listen on 127.0.0.1 or localhost)" } : view;
    }

    // A server never ends by itself in a good run.
    private async Task Watch(WorkshopLiveStep step)
    {
        var code = await Exit(step).ConfigureAwait(false);
        if (step.State == WorkshopStepState.Running && Listening(step.Port ?? 0).Problem is { } taken)
        {
            Fail(step, taken, code);
        }

        Close(WorkshopRunState.Crashed, string.Create(CultureInfo.InvariantCulture, $"the server '{step.Step.Name}' ended by itself with {code}"), step, code);
    }

    private static async Task<int> Exit(WorkshopLiveStep step)
    {
        var process = step.Process ?? throw new UnreachableException("the step has started");
        await process.WaitForExitAsync().ConfigureAwait(false);
        return process.ExitCode;
    }

    private void Fail(WorkshopLiveStep step, string problem, int? code = null) => Close(WorkshopRunState.Failed, $"step '{step.Step.Name}': {problem}", step, code);

    private void Close(WorkshopRunState state, string? detail, WorkshopLiveStep? step = null, int? code = null)
    {
        lock (_gate)
        {
            if (_cause is not null)
            {
                return;
            }

            _cause = state;
            _state = WorkshopRunState.Stopping;
            _detail = detail;
            if (step is not null)
            {
                (step.State, step.ExitCode) = (WorkshopStepState.Failed, code);
            }
        }

        _over.Cancel();
    }

    private async Task End()
    {
        var gone = await new WorkshopEnding(_parts.Processes, _parts.Limits, _parts.Clock).End(_record.Id, _record.Processes).ConfigureAwait(false);
        _ = await Task.WhenAny(Task.WhenAll(_steps.Select(static s => s.Printed)), Task.Delay(_lastLines, _parts.Clock, CancellationToken.None)).ConfigureAwait(false);
        if (gone)
        {
            _parts.Records.Forget(_record.Id);
        }

        foreach (var port in _steps.Select(static s => s.Port).OfType<int>())
        {
            _parts.Ports.Return(port);
        }

        Set(() =>
        {
            foreach (var step in _steps.Where(static s => s.State is not (WorkshopStepState.Done or WorkshopStepState.Failed)))
            {
                step.State = WorkshopStepState.Stopped;
            }

            _state = _cause ?? WorkshopRunState.Stopped;
            _detail = gone ? _detail : string.Join("; ", new[] { _detail, "some of its processes didn't end, and Sindri tries again when it starts next" }.OfType<string>());
            _endedAt = _parts.Clock.GetUtcNow();
        });
    }

    private void Set(Action change)
    {
        lock (_gate)
        {
            change();
        }
    }
}
