using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections.Polling;

namespace Aw.Sindri.Infrastructure.Connections.Polling;

/// <summary>The pages of one Linear 'issues' query read so far: the events of the asked kind newer than the cursor, and the newest time of ANY kind (the next cursor).</summary>
/// <param name="kind">The asked event kind.</param>
/// <param name="after">Only events after this are kept; null for a baseline, which keeps none.</param>
/// <param name="start">The cursor the poll began with.</param>
internal sealed class LinearFeed(EventKind kind, DateTimeOffset? after, string? start)
{
    private readonly List<PolledEvent> _events = [];
    private readonly Queue<PendingHistoryPage> _pendingHistory = [];

    /// <summary>Gets a value indicating whether this poll reads events (a cursor was saved) and is not a baseline.</summary>
    internal bool Reading { get; } = after is not null;

    internal IReadOnlyList<PolledEvent> Events => _events;

    internal PollCursorText Newest { get; private set; } = new PollCursorText(Text: null, At: null).Later(start);

    /// <summary>Gets the endCursor of the last page when Linear said there is another, else null.</summary>
    internal string? More { get; private set; }

    /// <summary>Gets a value indicating whether the outer issues pagination hit the page cap.</summary>
    internal bool IssuesCapped { get; private set; }

    /// <summary>Gets a value indicating whether some issue's comments or history had entries that were not read.</summary>
    internal bool NestedMore { get; private set; }

    /// <summary>Gets why the history could not be trusted ("history order"), or null.</summary>
    internal string? GapReason { get; private set; }

    /// <summary>Gets the immutable Linear viewer id when returned by the query, or null.</summary>
    internal string? ViewerId { get; private set; }

    internal void MarkIssuesCapped() => IssuesCapped = true;

    internal void MarkHistoryCapped() => NestedMore = true;

    internal bool TryTakeHistoryPage(out PendingHistoryPage? page) => _pendingHistory.TryDequeue(out page);

    internal Result<Unit> Add(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var issues = PollJson.Path(document.RootElement, "data", "issues");
            if (PollJson.Member(document.RootElement, "errors") is not null
                || PollJson.Member(issues ?? default, "nodes") is not { ValueKind: JsonValueKind.Array } nodes)
            {
                return SindriErrors.ConnectionProviderChanged.With("the issues answer is not the shape Sindri expects");
            }

            ViewerId ??= PollJson.Text(PollJson.Member(PollJson.Path(document.RootElement, "data", "viewer") ?? default, "id"));
            foreach (var issue in nodes.EnumerateArray())
            {
                if (after is not null)
                {
                    _events.AddRange(LinearEventMapper.Map(issue, kind, after, ViewerId));
                }

                Newest = LinearTimes.Newest(issue, Newest);
                NoteNested(issue);
            }

            var info = PollJson.Member(issues ?? default, "pageInfo") ?? default;
            More = PollJson.Member(info, "hasNextPage") is { ValueKind: JsonValueKind.True } ? PollJson.Text(PollJson.Member(info, "endCursor")) : null;
            return Unit.Value;
        }
        catch (JsonException)
        {
            return SindriErrors.ConnectionProviderChanged.With("the issues answer is not JSON");
        }
    }

    internal Result<Unit> AddHistoryPage(PendingHistoryPage pending, string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var issue = PollJson.Path(document.RootElement, "data", "issue");
            var history = PollJson.Member(issue ?? default, "history");
            if (PollJson.Member(document.RootElement, "errors") is not null
                || history is not { } hist
                || PollJson.Member(hist, "nodes") is not { ValueKind: JsonValueKind.Array })
            {
                return SindriErrors.ConnectionProviderChanged.With("the issue history answer is not the shape Sindri expects");
            }

            using var snapshot = JsonDocument.Parse(pending.IssueJson);
            if (after is { } floor)
            {
                _events.AddRange(LinearEventMapper.MapHistoryPage(snapshot.RootElement, hist, kind, floor, ViewerId));
                Newest = LinearTimes.NewestInList(hist, Newest);
                QueueOrFlagHistory(pending.IssueId, pending.IssueJson, hist, floor, pending.Page + 1);
            }

            return Unit.Value;
        }
        catch (JsonException)
        {
            return SindriErrors.ConnectionProviderChanged.With("the issue history answer is not JSON");
        }
    }

    private void NoteNested(JsonElement issue)
    {
        NestedMore |= LinearTimes.CommentsHaveMore(issue);
        if (after is not { } floor || PollJson.Member(issue, "history") is not { } history)
        {
            return;
        }

        QueueOrFlagHistory(PollJson.Text(PollJson.Member(issue, "id")), issue.GetRawText(), history, floor, nextPage: 1);
    }

    private void QueueOrFlagHistory(string? issueId, string issueJson, JsonElement history, DateTimeOffset floor, int nextPage)
    {
        if (!LinearTimes.HistoryPageMissing(history, floor, out var oldestFirst))
        {
            return;
        }

        if (!oldestFirst && issueId is not null && LinearTimes.EndCursor(history) is { } endCursor)
        {
            _pendingHistory.Enqueue(new PendingHistoryPage(issueId, issueJson, endCursor, nextPage));
            return;
        }

        NestedMore = true;
        GapReason = oldestFirst ? "Linear served the history oldest first (history order), so newer entries may be missing" : GapReason;
    }

    internal sealed record PendingHistoryPage(string IssueId, string IssueJson, string EndCursor, int Page);
}
