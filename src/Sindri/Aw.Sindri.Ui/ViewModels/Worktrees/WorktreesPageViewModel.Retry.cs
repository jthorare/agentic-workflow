using Aw.Sindri.Ui.Api.Worktrees;

namespace Aw.Sindri.Ui.ViewModels.Worktrees;

/// <summary>Try again (<see cref="WorktreesPageViewModel"/>, continued): the whole list after a failed read, else only what git was too slow for (issue 5497).</summary>
internal sealed partial class WorktreesPageViewModel
{
    private bool _retrying;
    private int? _cap;
    private IReadOnlyList<string> _untrackedNotRead = [];

    /// <summary>Reads the whole list after a failed read, and only the missing parts after one that left some out. The button says so while it reads, which can take 20 s. A second press while it reads does nothing.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the list is shown.</returns>
    internal async Task Retry(CancellationToken cancellationToken)
    {
        if (_url is not { } url || _retrying)
        {
            return;
        }

        (_retrying, RetryText) = (true, Labels.ReadingWorktrees);
        try
        {
            await (HasNotRead ? ReadMissing(url, cancellationToken) : Refresh(url, cancellationToken)).ConfigureAwait(true);
        }
        finally
        {
            (_retrying, RetryText) = (false, Labels.TryAgain);
        }
    }

    private async Task ReadMissing(Uri url, CancellationToken cancellationToken)
    {
        var ids = Rows.Where(static r => r.View.NotRead).Select(static r => r.View.WorktreeId).OfType<string>().ToList();
        var repos = _untrackedNotRead;
        var read = await _api.ListWorktreesAgain(url, ids, repos, cancellationToken).ConfigureAwait(true);
        if (read.IsError)
        {
            Failed(read.Error);
            return;
        }

        // why the rows as they are now: a whole read can end while this one runs, and what it knows stays
        var answered = read.Value.Worktrees;
        List<WorktreeView> rows = [.. Rows.Select(r => Newer(r.View, ids, answered)).OfType<WorktreeView>()];
        var known = rows.Select(static w => w.Path).ToHashSet(StringComparer.Ordinal);
        rows.AddRange(answered.Where(w => !w.Tracked && known.Add(w.Path)));
        Show(rows, _cap, [.. (read.Value.UntrackedNotRead ?? []).Intersect(_untrackedNotRead, StringComparer.Ordinal)]);
    }

    // the answer for a row that was asked again, null when it is gone by now; any other row as it is
    private static WorktreeView? Newer(WorktreeView shown, List<string> asked, IReadOnlyList<WorktreeView> answered) =>
        shown is { NotRead: true, WorktreeId: { } id } && asked.Contains(id, StringComparer.Ordinal) ? answered.FirstOrDefault(w => string.Equals(w.WorktreeId, id, StringComparison.Ordinal)) : shown;
}
