using System.Globalization;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// One run: it pre-allocates ports for all server steps, starts steps in dependency order, waits until each is done or ready, and then waits until something ends it.
/// What ends it first is why it ended: a person's stop, a step that failed, a native app that closed, or a server that ended by itself.
/// </summary>
internal sealed class WorkshopLiveRun : IDisposable
{
    private static readonly TimeSpan _lastLines = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _appSettle = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _over = new();
    private readonly WorkshopRunParts _parts;
    private readonly WorkshopLeftovers _left;
    private readonly WorkshopPlan _plan;
    private readonly WorkshopTarget _target;
    private readonly WorkshopMask _mask;
    private readonly IReadOnlyList<WorkshopLiveStep> _steps;
    private readonly WorkshopPortHolders _holders;
    private WorkshopRunRecord _record;
    private WorkshopRunState _state = WorkshopRunState.Starting;
    private WorkshopRunState? _cause;
    private string? _detail;
    private DateTimeOffset? _endedAt;

    /// <summary>Writes the run down and pre-allocates all server ports; nothing runs yet.</summary>
    /// <param name="parts">What it works with.</param>
    /// <param name="left">Takes the run over when its end is given up.</param>
    /// <param name="id">Its id.</param>
    /// <param name="approved">The checkout and the steps a person approved.</param>
    /// <exception cref="IOException">The record can't be written, so nothing may start.</exception>
    internal WorkshopLiveRun(WorkshopRunParts parts, WorkshopLeftovers left, string id, ApprovedWorkshop approved)
    {
        (_parts, _left, _plan) = (parts, left, approved.Plan);
        _target = approved.Target;
        _holders = new WorkshopPortHolders(parts.Processes);
        _mask = new WorkshopMask(parts.Scrubber);
        _mask.Hide(_plan.SettingsFiles.SelectMany(static f => f.Values.Values));   // of every step, because an earlier one can print a later one's file
        _record = new WorkshopRunRecord(id, parts.Processes.Boot, _target.Repo, _target.Worktree, parts.Clock.GetUtcNow(), []);
        parts.Records.Write(_record);
        _steps = [.. _plan.Steps.Select(s => new WorkshopLiveStep(s, NeedsPort(s) ? parts.Ports.Take() : null))];
    }

    /// <summary>Gets when the run and all it started have ended.</summary>
    internal Task Ended { get; private set; } = Task.CompletedTask;

    /// <summary>Gets whether its end was given up, so it is one of the left runs now.</summary>
    internal bool GivenUp { get; private set; }

    /// <summary>Gets its id.</summary>
    internal string Id => _record.Id;

    /// <summary>Starts the first step and goes on by itself.</summary>
    internal void Begin() => Ended = Task.Run(Drive, CancellationToken.None);

    /// <summary>Ends the run because someone asked for it.</summary>
    /// <param name="why">The reason to show, or null.</param>
    internal void Stop(string? why = null) => Close(WorkshopRunState.Stopped, why);

    /// <summary>The run as it may be shown. Each time it looks again who has the ports, so an address is shown only while the server itself answers there.</summary>
    /// <returns>The run.</returns>
    internal WorkshopRun Show()
    {
        var views = _steps.Where(s => _state == WorkshopRunState.Ready && s.Port is not null).ToDictionary(static s => s, Listening);
        lock (_gate)
        {
            var steps = _steps.Select(s => s.Show(_mask)).ToList();
            var (state, detail, url) = (_state, _detail, (string?)null);
            if (_state == WorkshopRunState.Ready)
            {
                (state, detail, url) = WorkshopReadiness.Of(_steps, views, steps, detail);
            }

            return new WorkshopRun(WorkshopRunId.From(_record.Id), _target.Repo, _target.Worktree, state, detail is null ? null : _mask.Show(detail), url, _record.StartedAt, _endedAt, steps);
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

    private static bool NeedsPort(WorkshopStep step) =>
        step.Kind == WorkshopStepKind.Server || (step.Kind == WorkshopStepKind.App && step.Ready is not null);

    private async Task Drive()
    {
        try
        {
            foreach (var step in _steps)
            {
                await Run(step).ConfigureAwait(false);
            }

            Set(() => _state = _cause is null ? WorkshopRunState.Ready : _state);
            await _parts.Learn(Show, _plan, _over.Token).ConfigureAwait(false);
            await WorkshopPortGuard.Watch(_steps, Listening, (step, wrong) => Fail(step, wrong), _parts, _over.Token).ConfigureAwait(false);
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
        else if (step.Step.Kind == WorkshopStepKind.App && step.Step.Ready is null)
        {
            _ = Watch(step);
            await SettleApp(step).ConfigureAwait(false);
        }
        else
        {
            _ = Watch(step);
            await WaitReady(step).ConfigureAwait(false);
        }

        _over.Token.ThrowIfCancellationRequested();
    }

    private string? Start(WorkshopLiveStep step)
    {
        if (WorkshopLauncher.Folder(_target.Worktree, step.Step) is not { } folder)
        {
            return "its folder leads out of the repo";
        }

        var settings = _plan.SettingsOf(step.Step);
        if (settings is { Found: false })
        {
            return $"its settings file {settings.Path} isn't there";
        }

        if (step.Port is { } own && _holders.Before(own) is { } taken)
        {
            return taken;
        }

        var ports = _steps.Where(static s => s.Port is not null).ToDictionary(static s => s.Step.Name, static s => s.Port ?? 0, StringComparer.Ordinal);
        var env = WorkshopEnvironment.Of(_parts.Environment, step.Step, settings?.Values, ports, _record.Id);
        var (process, problem) = WorkshopLauncher.Start(step.Step.Words(ports), folder, env);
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
            var code = await step.Exit().WaitAsync(_parts.Limits.Command, _parts.Clock, _over.Token).ConfigureAwait(false);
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

    private async Task SettleApp(WorkshopLiveStep step)
    {
        await Task.Delay(_appSettle, _parts.Clock, _over.Token).ConfigureAwait(false);
        Set(() => step.State = step.State == WorkshopStepState.Running ? WorkshopStepState.Ready : step.State);
    }

    private async Task WaitReady(WorkshopLiveStep step)
    {
        var limit = step.Step.ReadyTimeout ?? _parts.Limits.Ready;
        if (await WorkshopReadiness.Wait(step, limit, Listening, _parts.Clock, _over.Token).ConfigureAwait(false) is { } problem)
        {
            Fail(step, problem);
            return;
        }

        Set(() => step.State = step.State == WorkshopStepState.Running ? WorkshopStepState.Ready : step.State);
    }

    private WorkshopPortView Listening(WorkshopLiveStep step) => _holders.After(step.Port ?? 0, _record.Id, _record.Processes);

    private async Task Watch(WorkshopLiveStep step)
    {
        var code = await step.Exit().ConfigureAwait(false);
        if (step.Step.Kind == WorkshopStepKind.App && code == 0 && step.State == WorkshopStepState.Ready)
        {
            Close(WorkshopRunState.Stopped, $"the app '{step.Step.Name}' closed");
            return;
        }

        if (step.Port is not null && step.State == WorkshopStepState.Running && Listening(step).Problem is { } taken)
        {
            Fail(step, taken, code);
        }

        var kind = step.Step.Kind == WorkshopStepKind.App ? "app" : "server";
        Close(WorkshopRunState.Crashed, string.Create(CultureInfo.InvariantCulture, $"the {kind} '{step.Step.Name}' ended by itself with {code}"), step, code);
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
        var known = _record.Processes.ToHashSet();
        var gone = await new WorkshopEnding(_parts.Processes, _parts.Limits, _parts.Clock).End(_record.Id, known).ConfigureAwait(false);
        _ = await Task.WhenAny(Task.WhenAll(_steps.Select(static s => s.Printed)), Task.Delay(_lastLines, _parts.Clock, CancellationToken.None)).ConfigureAwait(false);
        if (gone)
        {
            _parts.Records.Forget(_record.Id);
        }

        _parts.Ports.Return(_steps.Select(static s => s.Port).OfType<int>());

        Set(() =>
        {
            foreach (var step in _steps.Where(static s => s.State is not (WorkshopStepState.Done or WorkshopStepState.Failed)))
            {
                step.State = WorkshopStepState.Stopped;
            }

            _state = _cause ?? WorkshopRunState.Stopped;
            _endedAt = _parts.Clock.GetUtcNow();
        });
        if (!gone)
        {
            _left.Take(_record with { Processes = [.. known] }, Show());
            GivenUp = true;
        }
    }

    private void Set(Action change)
    {
        lock (_gate)
        {
            change();
        }
    }
}
