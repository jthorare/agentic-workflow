using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The review page's strip and panels (<see cref="ReviewPageViewModel"/>, continued; review page spec §6.2, §6.3).</summary>
internal sealed partial class ReviewPageViewModel
{
    internal TimeProvider Clock { get; }

    private string? OfflineNote(ReviewOfflineView? offline) =>
        offline is null ? null : ServedTime.Local(offline.Text, "as of ", offline.CachedAt, Clock.LocalTimeZone);

    /// <summary>The panels that render as cards (every panel that is not empty).</summary>
    public ObservableCollection<ReviewPanelViewModel> CardPanels { get; } = [];

    /// <summary>True when at least one panel renders as a card.</summary>
    public bool HasCardPanels => CardPanels.Count > 0;

    /// <summary>One muted line for absent sections not already in the strip; empty when none.</summary>
    public string EmptyPanelsText { get; private set => Set(ref field, value); } = string.Empty;

    private void ClearPanels()
    {
        Panels.Clear();
        CardPanels.Clear();
        OnChanged(nameof(HasCardPanels));
        EmptyPanelsText = string.Empty;
    }

    private void ShowLoadingPanels()
    {
        List<ReviewPanelViewModel> loading = [.. _defaultOrder.Select(static id => new ReviewPanelViewModel(id, ReviewPanelState.Loading, Labels.ReviewPanelReading, string.Empty, collapsed: false))];
        Patch(Panels, loading);
        Patch(CardPanels, loading);
        OnChanged(nameof(HasCardPanels));
        EmptyPanelsText = string.Empty;
    }

    private void ShowPanels(ReviewPage page)
    {
        List<ReviewStripPartView> parts = [.. page.Strip.Select(s => s with { Text = ServedTime.Local(s.Text, "threads from ", s.At, Clock.LocalTimeZone) })];
        var strip = parts.ToDictionary(s => s.Panel, s => s.Text, StringComparer.Ordinal);
        List<ReviewPanelViewModel> built = [.. page.Panels.Select(p => Panel(p, strip.GetValueOrDefault(p.Id, string.Empty)))];
        List<ReviewPanelViewModel> cards = [.. built.Where(static p => !p.CollapsesWhenEmpty)];
        HashSet<string> cardIds = new(cards.Select(static p => p.Id), StringComparer.Ordinal);
        Patch(Panels, built);
        Patch(CardPanels, cards);
        OnChanged(nameof(HasCardPanels));
        EmptyPanelsText = Labels.ReviewEmptyPanels(
            built.Where(p => p.CollapsesWhenEmpty && !strip.ContainsKey(p.Id))
                .Select(static p => ReviewPanelViewModel.EmptyNameOf(p.Id)));
        Patch(Strip, [.. parts.Select(s => Segment(s, page.Panels.FirstOrDefault(p => string.Equals(p.Id, s.Panel, StringComparison.Ordinal)), cardIds.Contains(s.Panel)))]);
    }

    // An empty panel says something is absent: grey and no pass glyph (#2791 item 5).
    private static ReviewStripSegmentViewModel Segment(ReviewStripPartView part, ReviewPanelView? panel, bool hasCard) =>
        panel is not null && string.Equals(panel.State, "empty", StringComparison.Ordinal)
            ? new ReviewStripSegmentViewModel(part.Panel, part.Text, StateGlyph.None, isLoading: false, isMuted: true) { CanJump = hasCard }
            : new ReviewStripSegmentViewModel(part.Panel, part.Text, StripGlyph(panel), isLoading: false) { CanJump = hasCard };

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

    // "Covers Ph5, REQ-E3": the distinct ids after the doc's name in each claimed ref, matching ReviewPageBuilder.
    private static string ClaimsOf(IReadOnlyList<ReviewClaimView>? claims) =>
        claims is { Count: > 0 } ? "Covers " + string.Join(", ", claims.Select(static c => c.Ref[(c.Ref.IndexOf('#', StringComparison.Ordinal) + 1)..]).Distinct(StringComparer.Ordinal)) : string.Empty;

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
        // why: the read that would have brought the newer page is gone, so the page offers Reload instead of saying that it reads
        if (State == ReviewPageState.Ready && _behind && !ShowsRetry)
        {
            OfflineText = Labels.ReviewReadStopped;
            ShowsRetry = true;
        }
    }

    /// <summary>Disposes the active load cancellation source.</summary>
    public void Dispose()
    {
        _load?.Cancel();
        _load?.Dispose();
        _load = null;
    }
}
