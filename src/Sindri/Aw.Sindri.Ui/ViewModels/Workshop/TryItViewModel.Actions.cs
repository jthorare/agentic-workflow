using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

#pragma warning disable CA1001 // why: the source has no timer and holds no resource; a new card or Leave cancels it and makes the next
/// <summary>"Try it" (continued): what a person does.</summary>
internal sealed partial class TryItViewModel
{
    /// <summary>Tries a card's app: the one that runs already, else the approved steps start at once, else the person is asked.</summary>
    /// <param name="target">The card.</param>
    /// <returns>A task that ends once the app is stopped or a person has to act.</returns>
    internal async Task Open(TryTarget target)
    {
        var token = Ask(target);
        if (url() is not { } address)
        {
            Fail(Labels.TryNotConnected);
            return;
        }

        Show(TryStage.Reading, Labels.TryReading);
        if (await FindWorktree(address, token).ConfigureAwait(true) is not { } worktree || token.IsCancellationRequested)
        {
            return;
        }

        _worktree = worktree;
        await ReadSetup(address, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        await Look(address, start: true, token).ConfigureAwait(true);
    }

    /// <summary>Approves the steps the person read, then starts them.</summary>
    internal async Task Approve()
    {
        if (!CanApprove || IsBusy || _workshop is not { } workshop || url() is not { } address)
        {
            return;
        }

        var token = _asked.Token;
        Busy(busy: true);
        var body = new ApproveWorkshopBody(workshop.Hash, workshop.Repo, workshop.Worktree, workshop.Doubt is null ? null : workshop.Commit);
        var answer = await api.ApproveWorkshop(address, body, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        Busy(busy: false);
        if (!answer.IsError)
        {
            await Start(address, token).ConfigureAwait(true);
        }
        else if (Is(answer.Error, ChangedCode))
        {
            await Look(address, start: false, token).ConfigureAwait(true);
            SetNote(Labels.TryChangedMeanwhile);
        }
        else
        {
            SetNote(answer.Error.Message);
        }
    }

    /// <summary>Starts again what stopped, crashed, failed or couldn't be read.</summary>
    internal Task StartAgain() => _target is { } target && !IsBusy && (CanStartAgain || CanRetry || CanLookAgain) ? Open(target) : Task.CompletedTask;

    /// <summary>Stops the app, or cancels its start.</summary>
    internal async Task Stop()
    {
        if (Stage is not (TryStage.Starting or TryStage.Live or TryStage.Stuck) || url() is not { } address)
        {
            return;
        }

        if (_run is not { } run)
        {
            _stopWanted = true;   // the start call isn't answered yet: what it starts is stopped as it arrives
            SetNote(Labels.TryCancelling);
            return;
        }

        var token = _asked.Token;
        Busy(busy: true);
        var answer = await api.StopWorkshop(address, run, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        Busy(busy: false);
        if (answer.IsError)
        {
            SetNote(answer.Error.Message);
        }
        else
        {
            await Apply(address, answer.Value, token).ConfigureAwait(true);
        }
    }

    /// <summary>Leaves "Try it"; the app keeps running.</summary>
    internal void Leave()
    {
        if (!IsOpen)
        {
            return;
        }

        _asked.Cancel();
        _asked = new CancellationTokenSource();
        _target = null;
        _run = null;
        Show(TryStage.None, string.Empty);
    }

    /// <summary>Leaves and goes back to the card.</summary>
    internal void Back()
    {
        if (_target is not null)
        {
            Leave();
            ClosePage?.Invoke();
            BackToCard?.Invoke();
        }
    }
}
#pragma warning restore CA1001
