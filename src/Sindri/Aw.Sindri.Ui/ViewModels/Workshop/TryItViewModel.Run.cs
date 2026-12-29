using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>"Try it" (continued): what a run says.</summary>
internal sealed partial class TryItViewModel
{
    private async Task Follow(Uri address, WorkshopRunView run, CancellationToken token)
    {
        _run = run.Id;
        Apply(run);
        var state = run.State;
        while (Goes(state))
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
            Apply(answer.Value);
        }
    }

    private static bool Goes(string state) => state switch
    {
        "starting" or "ready" or "stopping" or "still-running" => true,
        _ => false,
    };

    private void Apply(WorkshopRunView run)
    {
        if (string.Equals(run.State, "ready", StringComparison.Ordinal) && run.Url is { } page)
        {
            Answered(page);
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

    private static (TryStage Stage, string Heading)? Over(string state) => state switch
    {
        "stopped" => (TryStage.Stopped, Labels.TryStoppedTitle),
        "stopped-by-a-crash" => (TryStage.Crashed, Labels.TryCrashedTitle),
        "failed" => (TryStage.Failed, Labels.TryFailedTitle),
        _ => null,
    };

    private void Answered(string page)
    {
        if (Stage == TryStage.Live)
        {
            SetNote(string.Empty);
            return;
        }

        Show(TryStage.Live, Labels.TryRunning);
        ShowPage?.Invoke(page);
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
