using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The review page's strip and panels (<see cref="ReviewPageViewModel"/>, continued; review page spec §6.2, §6.3).</summary>
internal sealed partial class ReviewPageViewModel
{
    internal TimeProvider Clock { get; }

    private string? OfflineNote(ReviewOfflineView? offline) =>
        offline is null ? null : ServedTime.Local(offline.Text, "as of ", offline.CachedAt, Clock.LocalTimeZone);

    private void ShowPanels(ReviewPage page)
    {
        List<ReviewStripPartView> parts = [.. page.Strip.Select(s => s with { Text = ServedTime.Local(s.Text, "threads from ", s.At, Clock.LocalTimeZone) })];
        var strip = parts.ToDictionary(s => s.Panel, s => s.Text, StringComparer.Ordinal);
        Patch(Panels, [.. page.Panels.Select(p => Panel(p, strip.GetValueOrDefault(p.Id, string.Empty)))]);
        Patch(Strip, [.. parts.Select(s => Segment(s, page.Panels.FirstOrDefault(p => string.Equals(p.Id, s.Panel, StringComparison.Ordinal))))]);
    }

    // An empty panel says something is absent: grey and no pass glyph (#2791 item 5).
    private static ReviewStripSegmentViewModel Segment(ReviewStripPartView part, ReviewPanelView? panel) =>
        panel is not null && string.Equals(panel.State, "empty", StringComparison.Ordinal)
            ? new ReviewStripSegmentViewModel(part.Panel, part.Text, StateGlyph.None, isLoading: false, isMuted: true)
            : new ReviewStripSegmentViewModel(part.Panel, part.Text, StripGlyph(panel), isLoading: false);

    private ReviewPanelViewModel Panel(ReviewPanelView served, string summary)
    {
        var state = served.State switch
        {
            "empty" => ReviewPanelState.Empty,
            "error" => ReviewPanelState.Error,
            _ => ReviewPanelState.Ready,
        };
        var collapsed = _memory.Chosen(_settings, served.Id) ?? !(IsWide || string.Equals(served.Id, "requiredChecks", StringComparison.Ordinal));
        var data = served.Data;
        return new ReviewPanelViewModel(served.Id, state, served.Text ?? string.Empty, summary, collapsed, (panel, value) => _memory.Choose(_settings, panel.Id, value))
        {
            Checks = [.. (data.Checks ?? []).Select(c => new ReviewCheckRowViewModel(c))],
            DocItems = [.. (data.Doc?.Items ?? []).Select(i => new ReviewDocItemViewModel(i))],
            ClaimsText = ClaimsOf(data.Claims),
            Lines = Lines(served.Id, data),
        };
    }

    // "Covers Ph5, REQ-E3": the ids after the doc's name in each claimed ref.
    private static string ClaimsOf(IReadOnlyList<ReviewClaimView>? claims) =>
        claims is { Count: > 0 } ? "Covers " + string.Join(", ", claims.Select(c => c.Ref[(c.Ref.IndexOf('#', StringComparison.Ordinal) + 1)..])) : string.Empty;

    private static StateGlyph StripGlyph(ReviewPanelView? panel) => panel switch
    {
        null => StateGlyph.Ok,
        { State: "error" } => StateGlyph.Down,
        { Id: "requiredChecks", Data.Checks: { } checks } => checks.Any(c => string.Equals(c.Status, "fail", StringComparison.Ordinal)) ? StateGlyph.Down : checks.Any(c => !string.Equals(c.Status, "pass", StringComparison.Ordinal)) ? StateGlyph.Warning : StateGlyph.Ok,
        { Id: "risk", Data.Hits.Count: > 0 } => StateGlyph.Warning,
        { Id: "ci", Data.Runs: { } runs } => runs.Any(r => RunGlyph(r) == StateGlyph.Down) ? StateGlyph.Down : runs.Any(r => RunGlyph(r) == StateGlyph.Stale) ? StateGlyph.Stale : StateGlyph.Ok,
        _ => StateGlyph.Ok,
    };

    private static List<ReviewPanelLine> Lines(string id, ReviewPanelData data) => id switch
    {
        "testPlan" => [.. (data.Rows ?? []).Select(r => new ReviewPanelLine(r.Text, $"{r.Id}, verifies {string.Join(", ", r.Verifies)}", Url: null, r.Ticked ? StateGlyph.Ok : StateGlyph.None))],
        "ci" => [.. (data.Runs ?? []).Select(r => new ReviewPanelLine(r.Name, $"{r.Conclusion ?? r.Status} on {r.Sha7}", r.Url, RunGlyph(r)))],
        "evidence" => [.. (data.Items ?? []).Select(i => new ReviewPanelLine(i.Label, i.Kind, i.Url, StateGlyph.Ok))],
        "risk" => [.. (data.Hits ?? []).Select(h => new ReviewPanelLine(h.Path, h.Why, Url: null, StateGlyph.Warning))],
        "conversation" => [.. (data.Threads ?? []).Select(ThreadLine)],
        _ => [],
    };

    private static ReviewPanelLine ThreadLine(ReviewThreadView thread)
    {
        if (thread.Path is { Length: > 0 } path)
        {
            var where = thread.Line is { } line ? $"{path}:{line.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : path;
            var first = thread.Comments.Count > 0 ? $"{thread.Comments[0].Author}: {thread.Comments[0].Body}" : string.Empty;
            return new ReviewPanelLine(where, first, Url: null, thread.Resolved ? StateGlyph.Ok : StateGlyph.None);
        }

        var author = thread.Comments.Count > 0 ? thread.Comments[0].Author : thread.Id;
        var body = thread.Comments.Count > 0 ? thread.Comments[0].Body : string.Empty;
        return new ReviewPanelLine(author, body, Url: null, thread.Resolved ? StateGlyph.Ok : StateGlyph.None);
    }

    // One classifier for a run, in the strip and in the CI panel: skipped and neutral are fine, failed, cancelled and timed-out runs are down, a run still going is stale.
    private static StateGlyph RunGlyph(ReviewRunView run) =>
        !string.Equals(run.Status, "completed", StringComparison.Ordinal) ? StateGlyph.Stale : run.Conclusion switch
        {
            "success" or "skipped" or "neutral" => StateGlyph.Ok,
            _ => StateGlyph.Down,
        };

    /// <summary>Cancels any in-flight review page read (leaving Reviews, closing the review page, or switching PRs).</summary>
    internal void Cancel()
    {
        _reads++;
        Dispose();
    }

    /// <summary>Disposes the active load cancellation source.</summary>
    public void Dispose()
    {
        _load?.Cancel();
        _load?.Dispose();
        _load = null;
    }

    private async Task Read(CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        Dispose();
        var read = ++_reads;
        var load = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _load = load;
        try
        {
            var answer = await _api.ReadReviewPage(url, _repo, _number, load.Token).ConfigureAwait(true);
            if (read != _reads)
            {
                return;   // a newer read or leave happened: drop the stale answer
            }

            if (answer.IsSuccess)
            {
                var viewed = await StoredViewed(load.Token).ConfigureAwait(true);
                if (read == _reads)
                {
                    Show(answer.Value, viewed);
                }

                return;
            }

            Fail(answer.Error);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // superseded by a newer Open/Reload or cancelled on navigation away
        }
    }
}
