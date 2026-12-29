using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>"Try it" (continued): finding the worktree, its steps and a run that goes on.</summary>
internal sealed partial class TryItViewModel
{
    private CancellationToken Ask(TryTarget target)
    {
        _asked.Cancel();
        _asked = new CancellationTokenSource();
        ClosePage?.Invoke();
        _target = target;
        _run = null;
        _workshop = null;
        _isFileBad = false;
        _repo = string.Empty;
        _stopWanted = false;
        IsBusy = false;
        return _asked.Token;
    }

    private async Task<string?> FindWorktree(Uri address, CancellationToken token)
    {
        var list = await api.ListWorktrees(address, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return null;
        }

        if (list.IsError)
        {
            Fail(list.Error.Message);
            return null;
        }

        var ids = _target?.Worktrees ?? [];
        var found = ids.Select(id => list.Value.Worktrees.FirstOrDefault(w => string.Equals(w.WorktreeId, id, StringComparison.Ordinal))).FirstOrDefault(static w => w is not null);
        if (found is null)
        {
            Fail(Labels.TryNoWorktree);
        }

        _repo = found?.Repo ?? string.Empty;
        return found?.Path;
    }

    // A run that goes on already is taken up; otherwise the steps are read, and approved ones start when the person asked for that.
    private async Task Look(Uri address, bool start, CancellationToken token)
    {
        var runs = await api.ListWorkshopRuns(address, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        if (!runs.IsError && runs.Value.Runs.LastOrDefault(r => string.Equals(r.Worktree, _worktree, StringComparison.Ordinal) && Goes(r.State)) is { } running)
        {
            await Follow(address, running, token).ConfigureAwait(true);
            return;
        }

        var read = await api.GetWorkshop(address, repo: null, _worktree, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        if (read.IsError)
        {
            Refused(read.Error);
            return;
        }

        _workshop = read.Value;
        if (read.Value.Approved && start)
        {
            await Start(address, token).ConfigureAwait(true);
        }
        else
        {
            AskApproval(read.Value);
        }
    }

    private void Refused(Error error)
    {
        if (Is(error, NoFileCode))
        {
            Show(TryStage.NoFile, Labels.TryNoFileTitle, Labels.TryNoFileText);
        }
        else
        {
            _isFileBad = Is(error, BadFileCode);
            Fail(error.Message);
        }
    }

    private void AskApproval(WorkshopView workshop)
    {
        var changes = TrySteps.Changes(workshop.Previous, workshop.Steps);
        var text = workshop.Doubt is { } doubt ? Labels.TryDoubt(doubt) : Labels.TryAskDetail;
        Show(TryStage.Ask, changes.Count > 0 ? Labels.TryChangedTitle : Labels.TryAskTitle, text, new TryBody(TrySteps.Rows(workshop.Steps, workshop.SettingsFiles), changes, string.Empty));
    }

    private async Task Start(Uri address, CancellationToken token)
    {
        _run = null;
        _stopWanted = false;
        Show(TryStage.Starting, Labels.TryStarting);
        var answer = await api.StartWorkshop(address, new StartWorkshopBody(Repo: null, _worktree), token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        if (!answer.IsError)
        {
            _run = answer.Value.Id;
            if (_stopWanted)
            {
                await Stop().ConfigureAwait(true);
                return;
            }

            await Follow(address, answer.Value, token).ConfigureAwait(true);
        }
        else if (Is(answer.Error, NotApprovedCode) || Is(answer.Error, RunsCode))
        {
            await Look(address, start: false, token).ConfigureAwait(true);
        }
        else
        {
            Fail(answer.Error.Message);
        }
    }
}
