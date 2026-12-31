using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// Show older runs (<see cref="RunsViewModel"/>, continued; #3305): Sindri serves the newest 50 runs and says when older ones exist; each press reads the page past every
/// run shown so far and appends it under the rows, so the rows already shown stay and the list keeps its scroll. Each page is asked for by the oldest run shown (?before=), so a
/// run that came in or went away since moves nothing; a run already shown is still skipped, never listed twice. A re-read of the newest page keeps the older rows, and every run the new page pushed out.
/// </summary>
internal sealed partial class RunsViewModel
{
    private IReadOnlyList<WorkflowRunRowView> _newest = [];
    private List<WorkflowRunRowView> _older = [];
    private bool _olderMore;

    /// <summary>True when Sindri said older runs exist past the ones shown.</summary>
    public bool HasMore { get; private set { Set(ref field, value); OnChanged(nameof(CanShowMore)); } }

    /// <summary>True while the next page's read is on the way; a second press does nothing.</summary>
    public bool IsLoadingMore { get; private set { Set(ref field, value); OnChanged(nameof(CanShowMore)); OnChanged(nameof(ShowMoreText)); } }

    /// <summary>True when the last Show older runs read failed; the rows shown stay.</summary>
    public bool IsMoreFailed { get; private set { Set(ref field, value); OnChanged(nameof(ShowMoreText)); } }

    /// <summary>The sentence for a failed Show older runs read; empty otherwise.</summary>
    public string MoreFailedText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The button's words: "Show older runs", "Loading older runs…" while the read is on the way, "Try again" after a failed one.</summary>
    public string ShowMoreText => IsLoadingMore ? Labels.WfRunsLoadingOlder : IsMoreFailed ? Labels.WfTryAgain : Labels.WfRunsShowOlder;

    /// <summary>True when the button can be pressed: older runs exist and no read is on the way.</summary>
    public bool CanShowMore => HasMore && !IsLoadingMore;

    /// <summary>Reads the next page of older runs and appends it under the rows shown.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the page is shown or the failure is.</returns>
    internal async Task ShowMore(Uri url, CancellationToken cancellationToken)
    {
        if (!CanShowMore)
        {
            return;
        }

        // Older runs are asked for by the oldest run shown, not by a count: a run that came in or went away since the list was read moves nothing (#4557).
        var (slug, generation) = (Slug, _pageGeneration);
        var before = _newest.Concat(_older).Last().Id;
        (IsMoreFailed, MoreFailedText) = (false, string.Empty);   // the old failure line hides while the retry is on its way
        IsLoadingMore = true;
        Result<WorkflowRunList> page;
        try
        {
            page = await _api.WorkflowRunsPage(url, slug, before, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;   // cancelled: nothing to show, and the finally frees the button
        }
        finally
        {
            if (generation == _pageGeneration)
            {
                IsLoadingMore = false;   // a cancelled read frees the button too; another workflow's read leaves this one's state alone
            }
        }

        if (generation != _pageGeneration)
        {
            return;   // another workflow was opened since (even if the first one was opened again): this page is not for what is shown now
        }

        if (page.IsError)
        {
            (IsMoreFailed, MoreFailedText) = (true, Labels.WfRunsOlderFailed(page.Error));
            return;
        }

        Append(page.Value);
    }

    // An older page landed: its runs not shown yet go under the rows, and the button follows this page.
    private void Append(WorkflowRunList page)
    {
        var shown = Known();
        foreach (var run in page.Runs)
        {
            if (shown.Add(run.Id))
            {
                _older.Add(run);
                Keep(run);
            }
        }

        (_olderMore, _more) = (page.More, page.More);   // the count and the no-match line say "N+" while older runs are left
        HasMore = page.More;
        Apply();   // the table's filters and count see the older rows too
        Recount();
    }

    // The newest page just landed (it rebuilt the rows): the older rows go back under it, with every run the new page pushed out of the old one, and the button follows
    // the last older page while there is one, else the newest page.
    private void Paged(WorkflowRunList newest)
    {
        // A page of older runs on the way counts as older rows shown: the runs the new page pushed off the top stay, and the page, which starts after the oldest of them, lands under them.
        if (_older.Count > 0 || IsLoadingMore)
        {
            var onTop = newest.Runs.Select(static r => r.Id).ToHashSet(StringComparer.Ordinal);
            var wasEmpty = _older.Count == 0;
            _older = [.. _newest.Concat(_older).Where(r => onTop.Add(r.Id))];
            _older.ForEach(Keep);
            _olderMore |= wasEmpty && _older.Count > 0;   // the press that is on the way saw older runs, so a failed page still offers Try again
            _more = _olderMore;
        }

        _newest = newest.Runs;
        HasMore = _older.Count > 0 ? _olderMore : newest.More;
        Apply();
        Recount();
    }

    // Another workflow, or one that is off: no older rows and no button.
    private void ForgetOlder()
    {
        (_newest, _older, _olderMore) = ([], [], false);
        (HasMore, IsMoreFailed, MoreFailedText) = (false, false, string.Empty);
    }

    // An older run joins the table's rows (the filters, the count and the ticks work on all of them).
    private void Keep(WorkflowRunRowView run)
    {
        var row = new RunRowViewModel(run, _clock, Title) { IsSelected = _ticked.Contains(run.Id) };
        Watch(row);
        _all.Add(row);
    }

    /// <summary>True when the run is on an older page (Show older runs): a re-read of the newest page does not bring its row again, so the row keeps the status it was loaded with.</summary>
    /// <param name="runId">The run.</param>
    /// <returns>True for a run of an older page.</returns>
    internal bool IsOnOlderPage(string runId) => _older.Exists(r => string.Equals(r.Id, runId, StringComparison.Ordinal));

    /// <summary>A run of an older page was read by id (#4689): when its status moved, its row is drawn again from what was read, in its place, and the head counts it as it is now.</summary>
    /// <param name="runId">The run.</param>
    /// <param name="run">The run as Sindri serves it now.</param>
    internal void Reread(string runId, WorkflowRunView run)
    {
        var (at, shown) = (_older.FindIndex(r => string.Equals(r.Id, runId, StringComparison.Ordinal)), _all.FindIndex(r => string.Equals(r.Id, runId, StringComparison.Ordinal)));
        if (at < 0 || shown < 0 || string.Equals(_older[at].Status, run.Status, StringComparison.Ordinal))
        {
            return;
        }

        _older[at] = _older[at] with { Status = run.Status, EndedAt = run.EndedAt, Error = run.Error, Outcome = RunOutcomeView.EndedWord(run.Status, run.Outcome?.Kind) };
        var row = new RunRowViewModel(_older[at], _clock, Title) { IsSelected = _ticked.Contains(runId) };
        Watch(row);
        _all[shown] = row;
        Apply();
        Recount();
    }

    private HashSet<string> Known() => new(_newest.Concat(_older).Select(static r => r.Id), StringComparer.Ordinal);

    private void Recount()
    {
        if (_older.Count == 0)
        {
            return;   // the newest page's own head stands
        }

        var all = _newest.Concat(_older).ToList();
        Head = Labels.WfRunsHead(all.Count(static r => string.Equals(r.Status, "running", StringComparison.Ordinal)), all.Count, _olderMore);
    }
}
