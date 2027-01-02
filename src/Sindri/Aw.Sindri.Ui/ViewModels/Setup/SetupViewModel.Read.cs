using Aw.Kernel;
using Aw.Sindri.Contracts.Setup;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Setup;

/// <summary>Reading the list (<see cref="SetupViewModel"/>, continued): on connect and after the events that can change it, newest answer wins, and what is shown when a read fails.</summary>
internal sealed partial class SetupViewModel
{
    /// <summary>Re-reads the list (on connect and on every event).</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the list is shown.</returns>
    internal Task Refresh(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        return Read(url, cancellationToken);
    }

    /// <summary>Reads again after a failed first read.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task Retry(CancellationToken cancellationToken) => _url is { } url ? Read(url, cancellationToken) : Task.CompletedTask;

    /// <summary>Re-reads the list and says whether the answer was shown (the shell's slow follow reads again soon after a read that failed; #2775).</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the list was read and shown.</returns>
    internal Task<bool> TryRefresh(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        return Read(url, cancellationToken);
    }

    /// <summary>The shell found nothing answering, or an answer again. With Sindri down no read is sent, so this is how the list learns it (#3054).</summary>
    /// <param name="down">True when nothing answers.</param>
    internal void SindriDown(bool down)
    {
        IsNotRunning = down;
        IsReading = !down && !HasSteps && !IsNotServed && !IsUnreadable && !IsFailed;
    }

    private async Task<bool> Read(Uri url, CancellationToken cancellationToken)
    {
        var read = ++_reads;
        var answer = await _api.Setup(url, cancellationToken).ConfigureAwait(true);
        if (read != _reads)
        {
            return false;   // a newer read was asked for since: its answer is the one to show
        }

        if (answer.IsSuccess)
        {
            Show(answer.Value, read);
        }
        else
        {
            Fail(answer.Error);
        }

        return answer.IsSuccess;
    }

    // A route this Sindri doesn't have marks only the card (it draws none); a shape this build can't read is a sentence; nothing answering is "Sindri isn't running" when there are
    // no steps to show, else the last good steps stay, marked stale. Any other failure is a sentence with a retry, or stale steps.
    private void Fail(Error error)
    {
        IsReading = false;
        if (error.Kind == ErrorKind.NotFound)
        {
            IsNotServed = true;
            _rows.Clear();   // a Sindri without the route shows only that, never the rows of an earlier read
            Steps.Clear();
        }
        else if (string.Equals(error.Code, SindriUiErrors.BadAnswer.Code, StringComparison.Ordinal))
        {
            IsUnreadable = true;
        }
        else if (Steps.Count > 0)
        {
            IsStale = true;
        }
        else if (string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal))
        {
            IsNotRunning = true;
        }
        else
        {
            (IsFailed, FailedText) = (true, Labels.SetupFailed(error));
        }

        Fold();
    }

    // The first time the list shows and no step opens by itself, the first one still to do opens: a first run starts at its first step.
    private void OpenTheFirstStep()
    {
        if (!_hasRead && Steps.All(s => !s.IsOpen) && Steps.FirstOrDefault(s => !s.IsFinished) is { } first)
        {
            first.IsOpen = true;
        }
    }

    private void Show(SetupView view, int read)
    {
        var said = new List<string>();
        var served = new List<SetupStepViewModel>(view.Steps.Count);
        foreach (var step in view.Steps.Where(s => !string.Equals(s.Id, RetiredRecipesStep, StringComparison.Ordinal)))   // a Sindri from before the recipe engine went still lists it
        {
            served.Add(Place(step, served.Count + 1, read, said));
        }

        Forget(view);
        Patch.To(Steps, served);
        (IsReading, IsNotServed, IsUnreadable, IsStale, IsFailed, IsNotRunning, FailedText) = (false, false, false, false, false, false, string.Empty);
        OpenTheFirstStep();
        _hasRead = true;
        Fold();
        if (said.Count > 0)
        {
            Live.Say(string.Join(". ", said));
        }
    }

    // The row of a step: the one kept from an earlier read, updated in place, or a new one.
    private SetupStepViewModel Place(SetupStepView step, int number, int read, List<string> said)
    {
        if (_rows.TryGetValue(step.Id, out var kept))
        {
            if (kept.Update(step, keepWorking: read <= _holdUntil) && _hasRead)
            {
                said.Add(Labels.SetupChanged(kept.Title, kept.ChipWord));
            }

            return kept;
        }

        var row = new SetupStepViewModel(step, number, ActionOf);
        _ = row.Update(step);
        Attach(row);
        _rows[step.Id] = row;
        return row;
    }

    private void Forget(SetupView view)
    {
        var present = new HashSet<string>(view.Steps.Select(s => s.Id), StringComparer.Ordinal);
        foreach (var gone in _rows.Keys.Where(k => !present.Contains(k)).ToList())
        {
            _ = _rows.Remove(gone);
        }
    }
}
