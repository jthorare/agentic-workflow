using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Aw.Forge.Tests.GitHub;

/// <summary>
/// A scripted GitHub that serves one pull request (acme/widgets#7) for the strict observation: REST lists with Link paging,
/// the GraphQL thread connection with cursors, the branch with its protection, rulesets, compare, checks and statuses. Each
/// fault the observation must notice can be switched on. It records every request and never reaches a network.
/// </summary>
internal sealed class ObserveServer : HttpMessageHandler
{
    internal const string Repo = "/repos/acme/widgets";
    internal const int PageSize = 100;
    internal const long RepoId = 4242;
    internal const long BuildApp = 15368;

    private readonly List<(HttpMethod Method, Uri Url, string? Authorization)> _seen = [];
    private int _pullReads;
    private int _branchReads;
    private int _threadWalks;

    /// <summary>Review threads on the pull request; thread i's root comment id is 1000 + i.</summary>
    internal int Threads { get; set; }

    /// <summary>The totalCount the thread connection reports when it is not <see cref="Threads"/> (a count mismatch).</summary>
    internal int? ReportedThreads { get; set; }

    /// <summary>How many reads of the thread connection (each starts at the first page) report <see cref="ReportedThreads"/>; later ones report the true count.</summary>
    internal int MismatchedWalks { get; set; } = int.MaxValue;

    /// <summary>When set, the second read of the thread connection serves this many threads (a pull that changes between two reads).</summary>
    internal int? ThreadsOnSecondWalk { get; set; }

    /// <summary>When set, every thread page says another follows and hands out a cursor never seen before (a connection that never ends).</summary>
    internal bool EndlessThreads { get; set; }

    /// <summary>Thread indexes (0-based) that are unresolved; every other thread is resolved.</summary>
    internal HashSet<int> Unresolved { get; } = [];

    /// <summary>The head the n-th pull read (0-based) answers; the default never moves.</summary>
    internal Func<int, string> HeadAt { get; set; } = _ => Head;

    /// <summary>The base tip the n-th branch read (0-based) answers; the default never moves.</summary>
    internal Func<int, string> BaseAt { get; set; } = _ => BaseTip;

    /// <summary>The branch's protection: a JSON value for "protection", or null for an unprotected branch.</summary>
    internal string? Protection { get; set; } = "{\"enabled\":true,\"required_status_checks\":{\"checks\":[{\"context\":\"build\",\"app_id\":15368}]}}";

    /// <summary>The status the branch read answers when it isn't 200.</summary>
    internal HttpStatusCode BranchStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>The ruleset rules for the branch, as a JSON array.</summary>
    internal string Rules { get; set; } = "[]";

    /// <summary>The check runs on the head, as JSON objects.</summary>
    internal List<string> CheckRuns { get; } = [Run("build", BuildApp, "success")];

    /// <summary>What the read of the head's workflow runs answers.</summary>
    internal string Workflows { get; set; } = "{\"workflow_runs\":[]}";

    /// <summary>The commit statuses on the head, as JSON objects, newest first.</summary>
    internal List<string> Statuses { get; } = [];

    /// <summary>When set, the n-th pull read (0-based) from 1 on answers a pull with no head sha.</summary>
    internal bool HeadlessReread { get; set; }

    /// <summary>The reviews, as JSON objects.</summary>
    internal List<string> Reviews { get; } = [];

    /// <summary>What the permission read answers per login; a login that is not here is not found.</summary>
    internal Dictionary<string, string> Permissions { get; } = new(StringComparer.Ordinal);

    /// <summary>The conversation comments, as JSON objects.</summary>
    internal List<string> Comments { get; } = [];

    /// <summary>Per path fragment, a fault for the given 1-based page of that list.</summary>
    internal Dictionary<string, (int Page, ObserveFault Fault)> Faults { get; } = new(StringComparer.Ordinal);

    /// <summary>A fault for the given 1-based page of the GraphQL thread connection.</summary>
    internal (int Page, ObserveFault Fault)? ThreadFault { get; set; }

    /// <summary>Extra filler pages served on the inline comments list, past the real ones (for the page limit).</summary>
    internal int FillerPages { get; set; }

    /// <summary>The list <see cref="FillerPages"/> lengthens: the inline comments unless a test names the reviews or the conversation comments.</summary>
    internal string FillerList { get; set; } = "pulls/7/comments";

    internal static string Head { get; } = new('a', 40);

    internal static string BaseTip { get; } = new('b', 40);

    internal static string MergeBase { get; } = new('c', 40);

    internal IReadOnlyList<(HttpMethod Method, Uri Url, string? Authorization)> Seen => _seen;

    /// <summary>Requests that changed something on the forge: anything but a GET or the GraphQL endpoint.</summary>
    internal int Writes => _seen.Count(s => s.Method != HttpMethod.Get && !s.Url.AbsolutePath.EndsWith("/graphql", StringComparison.Ordinal));

    internal static string Run(string name, long appId, string conclusion, string? headSha = null) =>
        Inv($"{{\"name\":\"{name}\",\"status\":\"completed\",\"conclusion\":\"{conclusion}\",\"head_sha\":\"{headSha ?? Head}\",\"app\":{{\"id\":{appId},\"slug\":\"app{appId}\"}},\"completed_at\":\"2026-12-01T10:00:00Z\"}}");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _seen.Add((request.Method, request.RequestUri!, request.Headers.Authorization?.ToString()));
        if (!string.Equals(request.RequestUri!.Host, "api.github.com", StringComparison.Ordinal))
        {
            return Reply(HttpStatusCode.OK, "[]");
        }

        if (request.Method == HttpMethod.Post && request.RequestUri.AbsolutePath == "/graphql")
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ThreadPage(body);
        }

        // why: GitHub's next links name the repository by id (/repositories/<id>/...); route them like /repos/acme/widgets/...
        var path = request.RequestUri.AbsolutePath.Replace(Inv($"/repositories/{RepoId}/"), Repo + "/", StringComparison.Ordinal);
        var page = Page(request.RequestUri);
        return path switch
        {
            Repo + "/pulls/7" => Pull(),
            Repo + "/branches/main" => Branch(),
            Repo + "/pulls/7/comments" => List(request.RequestUri, "pulls/7/comments", InlineComments(), page),
            Repo + "/pulls/7/reviews" => List(request.RequestUri, "pulls/7/reviews", Reviews, page),
            Repo + "/issues/7/comments" => List(request.RequestUri, "issues/7/comments", Comments, page),
            Repo + "/rules/branches/main" => List(request.RequestUri, "rules/branches/main", Items(Rules), page),
            _ when path.StartsWith(Repo + "/compare/", StringComparison.Ordinal) => Reply(HttpStatusCode.OK, Inv($"{{\"merge_base_commit\":{{\"sha\":\"{MergeBase}\"}}}}")),
            _ when path.EndsWith("/check-runs", StringComparison.Ordinal) => Checks(request.RequestUri, page),
            _ when path.EndsWith("/actions/runs", StringComparison.Ordinal) => Reply(HttpStatusCode.OK, Workflows),
            _ when path.EndsWith("/statuses", StringComparison.Ordinal) => List(request.RequestUri, "statuses", Statuses, page),
            _ when path.EndsWith("/permission", StringComparison.Ordinal) && Permissions.TryGetValue(path.Split('/')[^2], out var held) => Reply(HttpStatusCode.OK, Inv($"{{\"permission\":\"{held}\"}}")),
            _ => Reply(HttpStatusCode.NotFound, "{\"message\":\"Not Found\"}"),
        };
    }

    private static int Page(Uri url)
    {
        foreach (var part in url.Query.TrimStart('?').Split('&'))
        {
            if (part.StartsWith("page=", StringComparison.Ordinal))
            {
                return int.Parse(part[5..], CultureInfo.InvariantCulture);
            }
        }

        return 1;
    }

    private static List<string> Items(string array) =>
        [.. JsonDocument.Parse(array).RootElement.EnumerateArray().Select(e => e.GetRawText())];

    private HttpResponseMessage Pull()
    {
        var read = _pullReads++;
        var head = HeadlessReread && read > 0 ? string.Empty : HeadAt(read);
        var json = "{\"number\":7,\"state\":\"open\",\"draft\":true,\"mergeable\":true,\"html_url\":\"https://github.com/acme/widgets/pull/7\","
            + "\"head\":{\"ref\":\"feature\",\"sha\":\"" + head + "\",\"repo\":{\"full_name\":\"acme/widgets\"}},"
            + "\"base\":{\"ref\":\"main\",\"sha\":\"" + BaseTip + "\",\"repo\":{\"id\":" + RepoId.ToString(CultureInfo.InvariantCulture) + ",\"full_name\":\"acme/widgets\"}}}";
        return Reply(HttpStatusCode.OK, json);
    }

    private HttpResponseMessage Branch()
    {
        var tip = BaseAt(_branchReads++);
        if (BranchStatus != HttpStatusCode.OK)
        {
            return Reply(BranchStatus, "{\"message\":\"Resource not accessible by integration\"}");
        }

        var protection = Protection is null ? "\"protected\":false" : "\"protected\":true,\"protection\":" + Protection;
        return Reply(HttpStatusCode.OK, Inv($"{{\"name\":\"main\",\"commit\":{{\"sha\":\"{tip}\"}},{protection}}}"));
    }

    private List<string> InlineComments()
    {
        var items = new List<string>();
        for (var i = 0; i < Threads; i++)
        {
            items.Add(Inv($"{{\"id\":{1000 + i},\"body\":\"thread {i}\",\"path\":\"src/a.cs\",\"line\":{i + 1},\"position\":1,\"original_commit_id\":\"{Head}\",\"user\":{{\"id\":7,\"login\":\"dev\",\"type\":\"User\"}},\"created_at\":\"2026-12-01T09:00:00Z\",\"updated_at\":\"2026-12-01T09:00:00Z\",\"html_url\":\"https://github.com/acme/widgets/pull/7#discussion_r{1000 + i}\"}}"));
        }

        return items;
    }

    private HttpResponseMessage Checks(Uri url, int page)
    {
        if (Faults.TryGetValue("check-runs", out var fault) && fault.Page == page)
        {
            return Faulted(url, fault.Fault, page);
        }

        var pages = Math.Max(1, (CheckRuns.Count + PageSize - 1) / PageSize);
        var slice = string.Join(',', CheckRuns.Skip((page - 1) * PageSize).Take(PageSize));
        var body = Inv($"{{\"total_count\":{CheckRuns.Count},\"check_runs\":[{slice}]}}");
        return page < pages ? Reply(HttpStatusCode.OK, body, ("Link", NextLink(url, page + 1))) : Reply(HttpStatusCode.OK, body);
    }

    private HttpResponseMessage List(Uri url, string key, List<string> items, int page)
    {
        if (Faults.TryGetValue(key, out var fault) && fault.Page == page)
        {
            return Faulted(url, fault.Fault, page);
        }

        var pages = Math.Max(1, (items.Count + PageSize - 1) / PageSize) + (key == FillerList ? FillerPages : 0);
        var slice = items.Skip((page - 1) * PageSize).Take(PageSize);
        var link = page < pages ? NextLink(url, page + 1) : null;
        return Reply(HttpStatusCode.OK, "[" + string.Join(',', slice) + "]", link is null ? [] : [("Link", link)]);
    }

    // As GitHub does: the next link names the repository by its id, not its owner and name.
    private static string NextLink(Uri url, int page) =>
        Inv($"<https://api.github.com{url.AbsolutePath.Replace(Repo + "/", Inv($"/repositories/{RepoId}/"), StringComparison.Ordinal)}?per_page={PageSize}&page={page}>; rel=\"next\"");

    private static HttpResponseMessage Faulted(Uri url, ObserveFault fault, int page) => fault switch
    {
        ObserveFault.BadGateway => Reply(HttpStatusCode.BadGateway, string.Empty),
        ObserveFault.Malformed => Reply(HttpStatusCode.OK, "{\"message\":\"not a list\"}"),
        ObserveFault.RepeatLink => Reply(HttpStatusCode.OK, "[]", ("Link", NextLink(url, page))),
        ObserveFault.ForeignLink => Reply(HttpStatusCode.OK, "[]", ("Link", "<https://evil.example/steal?page=2>; rel=\"next\"")),
        ObserveFault.Throttle => Reply(HttpStatusCode.TooManyRequests, "{\"message\":\"slow down\"}", ("Retry-After", "42")),
        ObserveFault.Forbidden => Reply(HttpStatusCode.Forbidden, "{\"message\":\"Resource not accessible\"}"),
        ObserveFault.NotFound => Reply(HttpStatusCode.NotFound, "{\"message\":\"Not Found\"}"),
        ObserveFault.OtherPath => Reply(HttpStatusCode.OK, "[]", ("Link", "<https://api.github.com/repos/other/secret/pulls/7/comments?page=2>; rel=\"next\"")),
        ObserveFault.OtherRepoId => Reply(HttpStatusCode.OK, "[]", ("Link", "<https://api.github.com/repositories/999/pulls/7/comments?page=2>; rel=\"next\"")),
        ObserveFault.PartialGraphQl => Reply(HttpStatusCode.OK, "{\"data\":{\"repository\":{\"pullRequest\":{\"reviewThreads\":{\"totalCount\":1,\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[]}}}},\"errors\":[{\"message\":\"timeout\"}]}"),
        _ => throw new ArgumentOutOfRangeException(nameof(fault)),
    };

    private HttpResponseMessage ThreadPage(string body)
    {
        using var document = JsonDocument.Parse(body);
        var variables = document.RootElement.GetProperty("variables");
        var cursor = variables.TryGetProperty("c", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        var start = cursor is null ? 0 : int.Parse(cursor[1..], CultureInfo.InvariantCulture);
        CountWalk(cursor);
        var page = (start / PageSize) + 1;
        if (ThreadFault is { } fault && fault.Page == page)
        {
            return fault.Fault == ObserveFault.RepeatLink
                ? Reply(HttpStatusCode.OK, Connection(start, 0, hasNext: true, cursor: cursor ?? "c0"))
                : Faulted(new Uri("https://api.github.com/graphql"), fault.Fault, page);
        }

        return Reply(HttpStatusCode.OK, PlainPage(start));
    }

    // A request with no cursor starts a read of the connection.
    private void CountWalk(string? cursor)
    {
        if (cursor is not null)
        {
            return;
        }

        _threadWalks++;
        if (_threadWalks == 2 && ThreadsOnSecondWalk is { } changed)
        {
            Threads = changed;
        }
    }

    private string PlainPage(int start)
    {
        var count = Math.Min(PageSize, Threads - start);
        if (EndlessThreads)
        {
            return Connection(start, count, hasNext: true, Inv($"c{start + PageSize}"));
        }

        var hasNext = start + count < Threads;
        return Connection(start, count, hasNext, hasNext ? Inv($"c{start + count}") : null);
    }

    private string Connection(int start, int count, bool hasNext, string? cursor)
    {
        var nodes = Enumerable.Range(start, Math.Max(0, count)).Select(i =>
            Inv($"{{\"isResolved\":{(Unresolved.Contains(i) ? "false" : "true")},\"isOutdated\":false,\"comments\":{{\"nodes\":[{{\"databaseId\":{1000 + i}}}]}}}}"));
        var end = cursor is null ? "null" : "\"" + cursor + "\"";
        return Inv($"{{\"data\":{{\"repository\":{{\"pullRequest\":{{\"reviewThreads\":{{\"totalCount\":{(_threadWalks <= MismatchedWalks ? ReportedThreads : null) ?? Threads},\"pageInfo\":{{\"hasNextPage\":{(hasNext ? "true" : "false")},\"endCursor\":{end}}},\"nodes\":[{string.Join(',', nodes)}]}}}}}}}}}}");
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string body, params (string Name, string Value)[] headers)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        foreach (var (name, value) in headers)
        {
            _ = response.Headers.TryAddWithoutValidation(name, value);
        }

        return response;
    }

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
