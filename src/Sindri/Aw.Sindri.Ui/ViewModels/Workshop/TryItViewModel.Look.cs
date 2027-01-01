using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workshop;
using Aw.Sindri.Ui.Api.Worktrees;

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
        _repo = string.Empty;
        _isFileBad = false;
        _isFixAsked = false;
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

        var found = MatchWorktree(list.Value.Worktrees) ?? await RefreshWorktree(address, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return null;
        }

        if (found is null)
        {
            Fail(Labels.TryNoWorktree);
        }

        _repo = found?.Repo ?? string.Empty;
        return found?.Path;
    }

    private async Task<WorktreeView?> RefreshWorktree(Uri address, CancellationToken token)
    {
        if (_target?.Repo is not { Length: > 0 } repo)
        {
            return null;
        }

        var fresh = await api.ReadWorktrees(address, repo, token).ConfigureAwait(true);
        return token.IsCancellationRequested || fresh.IsError ? null : MatchWorktree(fresh.Value.Worktrees);
    }

    private WorktreeView? MatchWorktree(IReadOnlyList<WorktreeView> worktrees)
    {
        var ids = _target?.Worktrees ?? [];
        var byId = ids.Select(id => worktrees.FirstOrDefault(w => !w.Missing && string.Equals(w.WorktreeId, id, StringComparison.Ordinal))).FirstOrDefault(static w => w is not null);
        if (byId is not null)
        {
            return byId;
        }

        var sessions = _target?.Sessions ?? [];
        return sessions.Select(session => worktrees.FirstOrDefault(w => !w.Missing && MatchesSession(w.Session, session))).FirstOrDefault(static w => w is not null);
    }

    private static bool MatchesSession(string? worktreeSession, string cardSession)
    {
        if (string.IsNullOrEmpty(worktreeSession) || string.IsNullOrEmpty(cardSession))
        {
            return false;
        }

        if (cardSession.Contains('/', StringComparison.Ordinal))
        {
            return string.Equals(worktreeSession, cardSession, StringComparison.Ordinal);
        }

        var slash = worktreeSession.IndexOf('/', StringComparison.Ordinal);
        var bare = slash >= 0 ? worktreeSession[(slash + 1)..] : worktreeSession;
        return string.Equals(bare, cardSession, StringComparison.Ordinal);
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
            ShowNoFile();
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
