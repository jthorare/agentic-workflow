using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;

namespace Aw.Sindri.Infrastructure.Connections.Polling;

/// <summary>
/// IEventPoller for Linear over a plain HttpClient: one GraphQL 'issues' query with each issue's history and comments. The delivery key uses
/// ids (history entry plus label, state or assignee id), so it is the same on every poll and holds no provider text. The token goes only to
/// api.linear.app: an OAuth token as Bearer, a personal API key bare (as LinearClient sends it). A redirect is refused (SND-CONN-012). A 400
/// that says RATELIMITED is a rate-limited result, not a rejected cursor. The cursor is the newest createdAt seen; a null cursor is a baseline.
/// Pages are followed (pageInfo.endCursor) up to the page cap (including busy issue history pages when an issue id and endCursor are present);
/// past the cap <see cref="PollResult.Gap"/> is true. Provider text in the events is untrusted.
/// </summary>
/// <param name="http">The HTTP client; it must not follow redirects on its own.</param>
/// <param name="secrets">The connection secrets.</param>
/// <param name="clock">The clock a baseline falls back to when the provider has no events.</param>
/// <param name="pageCap">The most pages one poll reads.</param>
internal sealed class LinearEventPoller(HttpClient http, IConnectionSecrets secrets, TimeProvider clock, int pageCap = PollLimits.DefaultPageCap) : IEventPoller
{
    private const string Host = "api.linear.app";

    private const string HistoryNodes =
        "nodes { id createdAt addedLabels { id name } fromState { id name } toState { id name } fromAssignee { id name } toAssignee { id name } } pageInfo { hasNextPage endCursor }";

    private const string CommentNodes = "nodes { id createdAt body user { name } } pageInfo { hasNextPage }";

    private readonly PollerClient _client = new(http, secrets, Host, clock, bareKeys: true);

    public string Preset => "linear";

    public async ValueTask<Result<PollResult>> Poll(Connection connection, EventKind kind, string? cursor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (!PollCatalog.For(Preset).Contains(kind))
        {
            return SindriErrors.ConnectionProviderChanged.With($"{kind} is not a Linear event");
        }

        var after = PollJson.Time(cursor);
        var feed = new LinearFeed(kind, after, cursor);
        var state = new PollState(connection, feed, after, cursor, pageCap);
        var issuesOutcome = await PollIssues(state, cancellationToken).ConfigureAwait(false);
        if (issuesOutcome is { } early)
        {
            return early;
        }

        if (NeedsHistoryPagination(kind))
        {
            var historyOutcome = await PollPendingHistory(state, cancellationToken).ConfigureAwait(false);
            if (historyOutcome is { } historyEarly)
            {
                return historyEarly;
            }
        }

        return Finish(feed, capped: feed.IssuesCapped);
    }

    private static bool NeedsHistoryPagination(EventKind kind) =>
        kind == EventKind.LinearIssueAssigned || kind == EventKind.LinearIssueLabeled;

    private async ValueTask<Result<PollResult>?> PollIssues(PollState state, CancellationToken cancellationToken)
    {
        string? endCursor = null;
        while (true)
        {
            _ = state.TryTakePage();
            var request = new HttpRequestMessage(HttpMethod.Post, $"https://{Host}/graphql")
            {
                Content = new StringContent(Query(state.After, endCursor), Encoding.UTF8, "application/json"),
            };
            var answer = await _client.Send(state.Connection, request, state.Cursor is not null, cancellationToken).ConfigureAwait(false);
            if (answer.IsError || answer.Value.Body is not { } body)
            {
                return answer.IsError ? answer.Error : new PollResult([], state.Cursor, RateLimited: true, answer.Value.RetryAfter, Reason: answer.Value.Reason);
            }

            var added = state.Feed.Add(body);
            if (added.IsError)
            {
                return added.Error;
            }

            if (state.After is null || state.Feed.More is not { } more)
            {
                return null;
            }

            if (state.Remaining <= 0)
            {
                state.Feed.MarkIssuesCapped();
                return null;
            }

            endCursor = more;
        }
    }

    private async ValueTask<Result<PollResult>?> PollPendingHistory(PollState state, CancellationToken cancellationToken)
    {
        while (state.Feed.TryTakeHistoryPage(out var pending) && pending is not null)
        {
            if (!state.TryTakePage())
            {
                state.Feed.MarkHistoryCapped();
                break;
            }

            var request = new HttpRequestMessage(HttpMethod.Post, $"https://{Host}/graphql")
            {
                Content = new StringContent(HistoryQuery(pending.IssueId, pending.EndCursor), Encoding.UTF8, "application/json"),
            };
            var answer = await _client.Send(state.Connection, request, state.Cursor is not null, cancellationToken).ConfigureAwait(false);
            if (answer.IsError || answer.Value.Body is not { } body)
            {
                return answer.IsError ? answer.Error : new PollResult([], state.Cursor, RateLimited: true, answer.Value.RetryAfter, Reason: answer.Value.Reason);
            }

            var added = state.Feed.AddHistoryPage(pending, body);
            if (added.IsError)
            {
                return added.Error;
            }
        }

        return null;
    }

    private sealed class PollState(Connection connection, LinearFeed feed, DateTimeOffset? after, string? cursor, int pageCap)
    {
        internal Connection Connection { get; } = connection;

        internal LinearFeed Feed { get; } = feed;

        internal DateTimeOffset? After { get; } = after;

        internal string? Cursor { get; } = cursor;

        internal int Remaining { get; private set; } = pageCap;

        internal bool TryTakePage()
        {
            if (Remaining <= 0)
            {
                return false;
            }

            Remaining--;
            return true;
        }
    }

    // Comments only ask for entries newer than the cursor ($since), so their next page means real overflow and not old entries.
    private static string Fields(bool since)
    {
        // Issue.comments takes a filter; Issue.history takes none (a filter there is a GraphQL validation error), so history is cut on our side.
        var comments = since ? ", filter: { createdAt: { gt: $since } }" : string.Empty;
        return "id identifier title description url createdAt team { id key name } assignee { id name } state { id name type } labels { nodes { id name } } comments(first: 10"
            + comments + ") { " + CommentNodes + " } history(first: 25, orderBy: createdAt) { " + HistoryNodes + " }";
    }

    private static string Query(DateTimeOffset? after, string? endCursor)
    {
        var since = after is not null;
        var filter = since ? "filter: { updatedAt: { gt: $since } }, " : string.Empty;
        var declared = since ? "query($after: String, $since: DateTimeOrDuration)" : "query($after: String)";
        var query = declared + " { viewer { id } issues(after: $after, " + filter + "first: 50, orderBy: updatedAt) { nodes { " + Fields(since) + " } pageInfo { hasNextPage endCursor } } }";
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("query", query);
            writer.WriteStartObject("variables");
            if (endCursor is not null)
            {
                writer.WriteString("after", endCursor);
            }

            if (after is { } floor)
            {
                writer.WriteString("since", floor.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static string HistoryQuery(string issueId, string endCursor)
    {
        const string query = "query($id: String!, $after: String) { issue(id: $id) { history(first: 25, after: $after, orderBy: createdAt) { " + HistoryNodes + " } } }";
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("query", query);
            writer.WriteStartObject("variables");
            writer.WriteString("id", issueId);
            writer.WriteString("after", endCursor);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private Result<PollResult> Finish(LinearFeed feed, bool capped)
    {
        var gap = feed.Reading && (capped || feed.NestedMore);
        var events = feed.Events.DistinctBy(static e => e.DeliveryKey, StringComparer.Ordinal).OrderBy(static e => e.OccurredAt).ThenBy(static e => e.DeliveryKey, StringComparer.Ordinal).ToList();
        return new PollResult(events, feed.Newest.Text ?? PollCursorText.Now(clock.GetUtcNow()), RateLimited: false, RetryAfter: null, gap, Reason: feed.GapReason);
    }
}
