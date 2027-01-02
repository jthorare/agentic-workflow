using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>"Try it" (continued): what a run says.</summary>
internal sealed partial class TryItViewModel
{
    private async Task Follow(Uri address, WorkshopRunView run, CancellationToken token)
    {
        _run = run.Id;
        await Apply(address, run, token).ConfigureAwait(true);
        var state = run.State;
        while (Goes(state) && Stage is not (TryStage.Stopped or TryStage.Crashed or TryStage.Failed or TryStage.Error or TryStage.None))
        {
            try
            {
                await Task.Delay(string.Equals(state, "ready", StringComparison.Ordinal) ? _whileLive : _whileStarting, clock, token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            var answer = await api.GetWorkshopRun(address, run.Id, token).ConfigureAwait(true);
            if (token.IsCancellationRequested || !string.Equals(_run, run.Id, StringComparison.Ordinal))
            {
                return;
            }

            if (answer.IsError)
            {
                SetNote(Labels.TryLost(answer.Error.Message));
                continue;
            }

            state = answer.Value.State;
            await Apply(address, answer.Value, token).ConfigureAwait(true);
        }
    }

    private static bool Goes(string state) => state switch
    {
        "starting" or "ready" or "stopping" or "still-running" => true,
        _ => false,
    };

    private async Task Apply(Uri address, WorkshopRunView run, CancellationToken token)
    {
        if (string.Equals(run.State, "ready", StringComparison.Ordinal) && ReadyTarget(run) is { } page)
        {
            await Answered(address, run, page, token).ConfigureAwait(true);
        }
        else if (string.Equals(run.State, "still-running", StringComparison.Ordinal))
        {
            ClosePage?.Invoke();
            Show(TryStage.Stuck, Labels.TryStuckTitle, run.Detail ?? string.Empty);
        }
        else if (Over(run.State) is { } over)
        {
            Ended(over.Stage, over.Heading, run);
        }
        else
        {
            Starting(run);
        }
    }

    private static string? ReadyTarget(WorkshopRunView run) =>
        string.IsNullOrWhiteSpace(run.Url) ? null
        : !string.IsNullOrWhiteSpace(run.FrontDoorUrl) ? run.FrontDoorUrl
        : run.Url;

    private static (TryStage Stage, string Heading)? Over(string state) => state switch
    {
        "stopped" => (TryStage.Stopped, Labels.TryStoppedTitle),
        "stopped-by-a-crash" => (TryStage.Crashed, Labels.TryCrashedTitle),
        "failed" => (TryStage.Failed, Labels.TryFailedTitle),
        _ => null,
    };

    private async Task Answered(Uri address, WorkshopRunView run, string page, CancellationToken token)
    {
        if (Stage == TryStage.Live)
        {
            SetNote(string.Empty);
            return;
        }

        if (await ResolvePageTarget(address, run, page, token).ConfigureAwait(true) is not { } target)
        {
            return;
        }

        if (Stage is not (TryStage.Reading or TryStage.Starting))
        {
            return;
        }

        Show(TryStage.Live, Labels.TryRunning);
        ShowPage?.Invoke(target);
    }

    private async Task<WorkshopPageTarget?> ResolvePageTarget(Uri address, WorkshopRunView run, string page, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(run.FrontDoorUrl))
        {
            return new WorkshopPageTarget(page);
        }

        var answer = await api.GetWorkshopBootstrap(address, run.Id, token).ConfigureAwait(true);
        if (token.IsCancellationRequested || !string.Equals(_run, run.Id, StringComparison.Ordinal))
        {
            return null;
        }

        return ResolveBootstrap(run, answer);
    }

    private WorkshopPageTarget? ResolveBootstrap(WorkshopRunView run, Result<WorkshopBootstrapView> answer)
    {
        if (answer.IsError)
        {
            return ResolveBootstrapError(run, answer.Error);
        }

        var frontDoor = answer.Value.FrontDoorUrl ?? run.FrontDoorUrl;
        if (!string.IsNullOrWhiteSpace(frontDoor) && !string.IsNullOrWhiteSpace(answer.Value.BootstrapUrl))
        {
            return new WorkshopPageTarget(frontDoor, answer.Value.BootstrapUrl);
        }

        return !string.IsNullOrWhiteSpace(run.Url) ? new WorkshopPageTarget(run.Url) : null;
    }

    private WorkshopPageTarget? ResolveBootstrapError(WorkshopRunView run, Error error)
    {
        if (error.IsNotFound() && !string.IsNullOrWhiteSpace(run.Url))
        {
            return new WorkshopPageTarget(run.Url);
        }

        if (error.Kind == ErrorKind.Unavailable)
        {
            SetNote(Labels.TryLost(error.Message));
        }
        else
        {
            Fail(error.Message);
        }

        return null;
    }

    private void Starting(WorkshopRunView run)
    {
        var rows = run.Steps.Select(static (s, at) => new TryStepRow(Labels.TryStepName(at + 1, s.Name), Labels.TryStepState(s.State, s.Port)));
        var running = run.Steps.FirstOrDefault(static s => string.Equals(s.State, "running", StringComparison.Ordinal));
        Show(TryStage.Starting, Labels.TryStarting, body: new TryBody([.. rows], [], Last(running, 1)));
    }

    private void Ended(TryStage stage, string heading, WorkshopRunView run)
    {
        ClosePage?.Invoke();
        var failed = run.Steps.FirstOrDefault(static s => string.Equals(s.State, "failed", StringComparison.Ordinal));
        Show(stage, heading, run.Detail ?? string.Empty, new TryBody([], [], Last(failed, 12)));
    }

    private static string Last(WorkshopRunStepView? step, int count) => step is null ? string.Empty : string.Join('\n', step.Lines.TakeLast(count));

    private void Fail(string reason) => Show(TryStage.Error, Labels.TryErrorTitle, reason);

    private static bool Is(Error error, string code) => string.Equals(error.Code, code, StringComparison.Ordinal);

    private void Show(TryStage stage, string heading, string text = "", TryBody? body = null)
    {
        (Stage, Heading, Text, Note) = (stage, heading, text, string.Empty);
        (Steps, Changes, Lines) = body ?? new TryBody([], [], string.Empty);
        FixDraft = string.Empty;
        ShowAll();
    }

    private void SetNote(string note)
    {
        Note = note;
        OnChanged(nameof(Note));
        OnChanged(nameof(HasNote));
    }

    private void Busy(bool busy)
    {
        IsBusy = busy;
        OnChanged(nameof(IsBusy));
    }

    private void ShowAll() => OnChanged(string.Empty);
}
