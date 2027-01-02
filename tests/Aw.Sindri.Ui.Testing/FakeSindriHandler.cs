using System.Globalization;
using System.Net;
using System.Text;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Contracts.Jobs;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.Testing;

/// <summary>
/// Serves a <see cref="FakeSindriApi"/> over HTTP the way Sindri's API writes it (docs/csharp/sindri.md: camelCase JSON,
/// server-sent events with id = sequence and event = type), so the real client runs against the same model as the fake.
/// The JSON is written by hand here, not by the app's own context, so a field-name mistake in the app shows; the
/// refusals are Sindri's own goldens served verbatim, and GoldenContractTests holds the hand-written bodies to the
/// goldens' shape (UI spec E-17).
/// </summary>
/// <param name="server">The model.</param>
internal sealed partial class FakeSindriHandler(FakeSindriApi server) : HttpMessageHandler
{
    /// <summary>The requests seen, in order: the path and the headers the app's identity rests on (API §6).</summary>
    public IReadOnlyList<SeenRequest> Requests => [.. _requests];

    private readonly List<SeenRequest> _requests = [];
    private readonly List<string> _reviewBodies = [];

    /// <summary>The raw bodies the review route received, as the client wrote them (so a test checks the wire, not a round trip).</summary>
    public IReadOnlyList<string> ReviewBodies
    {
        get
        {
            lock (_requests)
            {
                return [.. _reviewBodies];
            }
        }
    }

    /// <summary>When set, the token Sindri holds: a request without it is refused with 403 SND-AUTH-001, as Sindri's caller check does.</summary>
    public string? RequiredToken { get; set; }

    /// <summary>When set, every route answers this status with this body instead.</summary>
    public (HttpStatusCode Code, string Body)? Override { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Record(request);
        if (server.Down)
        {
            throw new HttpRequestException("Connection refused (127.0.0.1)");
        }

        if (Refused(request) is { } refused)
        {
            return Task.FromResult(refused);
        }

        if (Override is { } o)
        {
            return Task.FromResult(Text(o.Code, o.Body, "application/json"));
        }

        return Route(request, cancellationToken);
    }

    private void Record(HttpRequestMessage request)
    {
        lock (_requests)
        {
            _requests.Add(new SeenRequest(
                request.RequestUri?.AbsolutePath ?? string.Empty,
                Header(request, "X-Sindri-Caller"),
                Header(request, "X-Sindri-Client"),
                Header(request, "X-Sindri-Terminal"),
                Header(request, "Origin"),
                Header(request, "X-Sindri-Token"),
                Header(request, "X-Sindri-After"),
                request.Method.Method,
                request.RequestUri?.Query ?? string.Empty));
        }
    }

    private async Task<HttpResponseMessage> Route(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!; // why: HttpClient always sets it on a sent request
        var after = long.TryParse(Header(request, "X-Sindri-After"), NumberStyles.None, CultureInfo.InvariantCulture, out var carried) ? carried : 0;
        // Order matters: CoreRoute answers first, so the lane-anchored arms below only see paths it declined.
        if (await CoreRoute(request, uri, after, cancellationToken) is { } core)
        {
            return core;
        }

        return uri.AbsolutePath switch
        {
            // LANE ANCHOR U3': add the Needs you routes as arms above the workflow-read arm, each a RouteAnswer from the goldens. Insert immediately above this marker, never between the markers.
            // LANE ANCHOR U8: add the workflow command routes as arms above the workflow-read arm, each a RouteAnswer from the goldens. Insert immediately below this marker, never between the markers.
            var path when IsProfile(request, path) => await ProfileRoute(request, cancellationToken),
            var path when IsServiceCommand(request, path) => await ServiceCommand(request, path, cancellationToken),
            "/sindri/context/map/refresh" when request.Method == HttpMethod.Post => Answer(Counted(await server.RefreshContextMap(uri, cancellationToken), server.RefreshContextMapAnswer)),
            { } path when path.StartsWith("/sindri/context/", StringComparison.Ordinal) => await ContextRoute(request, cancellationToken),
            // LANE ANCHOR U11a: the session reads, as arms above the workflow-read arm. Insert immediately below this marker, never between the markers.
            { } path when request.Method == HttpMethod.Get && (path == "/sindri/sessions" || path.StartsWith("/sindri/sessions/", StringComparison.Ordinal)) => await Sessions(uri, cancellationToken),
            { } path when IsJobsOrSandbox(path) => await JobsOrSandbox(request, path, cancellationToken),
            ReviewRoutes.Settings when request.Method == HttpMethod.Get || request.Method == HttpMethod.Put => await ReviewSettingsRoute(request, cancellationToken),
            "/sindri/code-index/status" when request.Method == HttpMethod.Get => Answer(Counted(await server.CodeIndexStatus(uri, cancellationToken), server.CodeIndexStatusAnswer)),
            "/sindri/index/status" when request.Method == HttpMethod.Get => Answer(Counted(await server.IndexStatus(uri, cancellationToken), server.IndexStatusAnswer)),
            "/sindri/setup" when request.Method == HttpMethod.Get => Answer(Counted(await server.Setup(uri, cancellationToken), server.SetupAnswer)),
            "/sindri/setup/repos" when request.Method == HttpMethod.Get => await ScanReposRoute(uri, cancellationToken),
            { } path when request.Method == HttpMethod.Post && IsSetupWrite(path) => await SetupWrite(request, path, cancellationToken),
            _ => Text(HttpStatusCode.NotFound, "{}", "application/json"),
        };
    }

    // The status, queue, item, decision and request routes, ahead of the lane anchors in Route; null when the path is not one of them.
    private async Task<HttpResponseMessage?> CoreRoute(HttpRequestMessage request, Uri uri, long after, CancellationToken cancellationToken)
    {
        return uri.AbsolutePath switch
        {
            "/sindri/ping" => await PingAnswer(uri, cancellationToken),
            "/sindri/status" => await StatusAnswer(uri, after, cancellationToken),
            "/sindri/events" => Events(After(uri), cancellationToken),
            "/sindri/commands" => Answer(Counted(await server.Commands(uri, cancellationToken), server.Catalog)),
            "/sindri/services" => Answer(Counted(await server.Services(uri, after), server.ServiceView)),
            "/sindri/views/rebuild" when request.Method == HttpMethod.Post => Answer(Counted(await server.RebuildViews(uri, cancellationToken), server.Rebuild)),
            "/sindri/queue" => Answer(Counted(await server.Queue(uri, after, cancellationToken), server.QueueView)),
            "/sindri/items" when request.Method == HttpMethod.Post =>
                Answer(Counted(await server.CreateItem(uri, await Body<CreateItemRequest>(request, cancellationToken), cancellationToken), server.Create)),
            var path when path.StartsWith("/sindri/items/", StringComparison.Ordinal) => await Item(request, path["/sindri/items/".Length..], after, cancellationToken),
            "/sindri/needs-you" when request.Method == HttpMethod.Get => Tagged(request, Counted(await server.NeedsYou(uri, after, cancellationToken), server.NeedsYouView)),
            "/sindri/decisions" when request.Method == HttpMethod.Get => Answer(Counted(await server.Decisions(uri, Flag(uri, "pending"), Query(uri, "item"), after, cancellationToken), server.DecisionsAnswer(Flag(uri, "pending"), Query(uri, "item")))),
            var path when request.Method == HttpMethod.Post && path.StartsWith("/sindri/decisions/", StringComparison.Ordinal) =>
                Answer(Counted(await server.Decide(uri, Uri.UnescapeDataString(path["/sindri/decisions/".Length..]), await Body<DecideRequest>(request, cancellationToken), cancellationToken), server.DecideAnswer(Uri.UnescapeDataString(path["/sindri/decisions/".Length..])))),
            "/sindri/requests" when request.Method == HttpMethod.Post =>
                Answer(Counted(await server.FileRequest(uri, await Body<FileRequestRequest>(request, cancellationToken), cancellationToken), server.Filed)),
            "/sindri/requests" when request.Method == HttpMethod.Get => Answer(Counted(await server.Requests(uri, Query(uri, "state"), Query(uri, "item"), after, cancellationToken), server.RequestsAnswer(Query(uri, "item")))),
            "/sindri/context/map/build" when request.Method == HttpMethod.Post => Answer(Counted(await server.BuildContextMap(uri, cancellationToken), server.BuildContextMapAnswer)),
            "/sindri/context/pages" when request.Method == HttpMethod.Post =>
                Answer(Counted(await server.SetContextPages(uri, await Body<PagesSetBody>(request, cancellationToken), cancellationToken), server.SetContextPagesAnswer)),
            _ => null,
        };
    }

    // The context routes (context spec §8): the call goes through the model (its counts, its refusals, the queue it keeps), then the
    // answer the model holds is served as it is. A key, an anchor or a path is only ever a query value.
    private async Task<HttpResponseMessage> ContextRoute(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!; // why: HttpClient always sets it on a sent request
        if (request.Method == HttpMethod.Post && uri.AbsolutePath.EndsWith("/map/review", StringComparison.Ordinal))
        {
            var sent = await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false); // why: the client always sends a body on this POST
            lock (_requests)
            {
                _reviewBodies.Add(sent);
            }

            _ = await server.ReviewDecision(uri, await Body<ReviewDecisionRequest>(request, cancellationToken), cancellationToken);
            return Answer(server.ReviewDecided);
        }

        if (request.Method == HttpMethod.Query && string.Equals(uri.AbsolutePath, "/sindri/context/pages/preview", StringComparison.Ordinal))
        {
            var paste = await Body<PagesPreviewBody>(request, cancellationToken).ConfigureAwait(false);
            _ = await server.ContextPagesPreview(uri, paste.Text, paste.Repo, cancellationToken).ConfigureAwait(false);
            return Answer(server.ContextPagesPreviewAnswer(paste));
        }

        if (request.Method == HttpMethod.Query
            && (string.Equals(uri.AbsolutePath, "/sindri/context/lenses", StringComparison.Ordinal) || string.Equals(uri.AbsolutePath, "/sindri/context/code", StringComparison.Ordinal)))
        {
            return await ContextQueryBody(request, uri, cancellationToken).ConfigureAwait(false);
        }

        return await ContextRead(uri, cancellationToken).ConfigureAwait(false);
    }

    // The context reads whose inputs are query values.
    private async Task<HttpResponseMessage> ContextRead(Uri uri, CancellationToken cancellationToken)
    {
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var limit = int.TryParse(query["limit"], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : (int?)null;
        switch (uri.AbsolutePath["/sindri/context/".Length..])
        {
            case "filemap":
                var files = new FileMapQuery(query["repo"] ?? string.Empty, Path: query["path"], UnmappedOnly: query["unmapped"] == "true", Draft: query["draft"] == "true", Cursor: query["cursor"], Limit: limit);
                _ = await server.FileMap(uri, files, cancellationToken);
                return Answer(server.FileMapFor(files));
            case "map/review":
                _ = await server.ReviewQueue(uri, limit, cancellationToken);
                return Answer(server.ReviewQueueBody());
            case "map/review/history":
                _ = await server.ReviewHistory(uri, limit, cancellationToken);
                return Answer(server.ReviewHistoryAnswer);
            default:
                return await ContextRecord(uri, query, cancellationToken);
        }
    }

    // QUERY /sindri/context/lenses and /code: the anchors are the JSON body, as the real routes read them.
    private async Task<HttpResponseMessage> ContextQueryBody(HttpRequestMessage request, Uri uri, CancellationToken cancellationToken)
    {
        if (uri.AbsolutePath.EndsWith("/lenses", StringComparison.Ordinal))
        {
            var lenses = await Body<LensesQuery>(request, cancellationToken).ConfigureAwait(false);
            _ = await server.Lenses(uri, lenses, cancellationToken).ConfigureAwait(false);
            return Answer(server.LensesAnswer(lenses));
        }

        var code = await Body<CodeQuery>(request, cancellationToken).ConfigureAwait(false);
        _ = await server.Code(uri, code, cancellationToken).ConfigureAwait(false);
        return Answer(server.CodeFor(code));
    }

    private async Task<HttpResponseMessage> ContextRecord(Uri uri, System.Collections.Specialized.NameValueCollection query, CancellationToken cancellationToken)
    {
        switch (uri.AbsolutePath["/sindri/context/".Length..])
        {
            case "node":
                _ = await server.Node(uri, query["key"] ?? string.Empty, cancellationToken);
                return Answer(server.NodeAnswer);
            case "query":
                var asked = query["q"] ?? string.Empty;
                _ = await server.QueryAnchors(uri, asked, cancellationToken, query["concept"]);
                return Answer(server.QueryAnswer(asked));
            case "sources":
                _ = await server.Sources(uri, cancellationToken);
                return Answer(server.SourcesAnswer);
            default:
                return await ContextMapRead(uri, query, cancellationToken);
        }
    }

    // The map's own reads: its status, the whole map and the publish job.
    private async Task<HttpResponseMessage> ContextMapRead(Uri uri, System.Collections.Specialized.NameValueCollection query, CancellationToken cancellationToken)
    {
        switch (uri.AbsolutePath["/sindri/context/".Length..])
        {
            case "map":
                _ = await server.MapStatus(uri, query["anchor"], cancellationToken);
                return Answer(server.MapStatusAnswer);
            case "map/whole":
                var whole = new WholeMapQuery(query["detail"], query["area"], [.. query.GetValues("locate") ?? []], query["mapVersion"], query["draft"] == "true", query["repo"], query["concept"], query["pagesInNoConcept"] == "true", int.TryParse(query["page"], out var page) ? page : 1, query["tab"]);
                _ = await server.WholeMap(uri, whole, cancellationToken);
                return Answer(server.WholeMapAnswer(whole));
            case "map/publish":
                _ = await server.MapPublish(uri, cancellationToken);
                return Answer(server.MapPublishAnswer);
            default:
                return await ConceptsRead(uri, query, cancellationToken);
        }
    }

    // The concept reads: the concepts and their glossary.
    private async Task<HttpResponseMessage> ConceptsRead(Uri uri, System.Collections.Specialized.NameValueCollection query, CancellationToken cancellationToken)
    {
        switch (uri.AbsolutePath["/sindri/context/".Length..])
        {
            case "concepts":
                var concepts = new ConceptsQuery(query["repo"] ?? string.Empty, query["cursor"], int.TryParse(query["limit"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit) ? limit : null, query["q"]);
                _ = await server.ContextConcepts(uri, concepts, cancellationToken);
                return Answer(server.ContextConceptsAnswer(concepts));
            case "concepts/glossary":
                var glossary = new ConceptGlossaryQuery(query["repo"] ?? string.Empty, query["mapVersion"]);
                _ = await server.ContextConceptGlossary(uri, glossary, cancellationToken);
                return Answer(server.ContextConceptGlossaryAnswer(glossary));
            case "pins/suggest":
                return await PinSuggest(uri, query, cancellationToken);
            case "pins":
                var repo = query["repo"] ?? string.Empty;
                _ = await server.ContextPins(uri, repo, cancellationToken);
                return Answer(server.ContextPinsAnswer(repo));
            default:
                return Text(HttpStatusCode.NotFound, "{}", "application/json");
        }
    }

    private async Task<HttpResponseMessage> PinSuggest(Uri uri, System.Collections.Specialized.NameValueCollection query, CancellationToken cancellationToken)
    {
        var defs = query.GetValues("def") ?? [];
        var lines = (query.GetValues("line") ?? []).Select((name, i) => new PinSuggestLine(name, defs.Length > i && defs[i].Length > 0 ? defs[i] : null)).ToList();
        var suggest = new PinSuggestQuery(query["repo"] ?? string.Empty, query["concept"], query["search"], int.TryParse(query["limit"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var most) ? most : null, lines.Count == 0 ? null : lines);
        _ = await server.ContextPinSuggest(uri, suggest, cancellationToken);
        return Answer(server.ContextPinSuggestAnswer(suggest));
    }

    // The session reads (collector spec CA-1, CA-2): through the model (a down server or a refusal answers as it does there), then the route's golden as the model has it.
    private async Task<HttpResponseMessage> Sessions(Uri uri, CancellationToken cancellationToken)
    {
        var parts = uri.AbsolutePath["/sindri/sessions".Length..].Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        switch (parts)
        {
            case []:
                var query = new SessionQuery(Query(uri, "provider"), Query(uri, "state"), Query(uri, "repo"), Flag(uri, "inWorkflow"), Query(uri, "board"));
                _ = await server.Sessions(uri, query, cancellationToken);
                return Answer(server.SessionListAnswer());
            case [var provider, var id]:
                _ = await server.Session(uri, provider, id, cancellationToken);
                return Answer(server.SessionOneAnswer(provider, id));
            case [var provider, var id, "last-message"]:
                _ = await server.EndedSessionMessage(uri, provider, id, cancellationToken);
                return Answer(server.EndedMessageAnswer);
            default:
                return Text(HttpStatusCode.NotFound, "{}", "application/json");
        }
    }

    private async Task<HttpResponseMessage> Jobs(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!; // why: HttpClient always sets it on a sent request
        var parts = uri.AbsolutePath["/sindri/jobs".Length..].Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        switch (parts)
        {
            case [] when request.Method == HttpMethod.Get:
                _ = await server.Jobs(uri, new JobQuery(Query(uri, "state"), Query(uri, "kind")), cancellationToken);
                return Answer(server.JobsAnswer);
            case [var id] when request.Method == HttpMethod.Get:
                _ = await server.Job(uri, id, cancellationToken);
                return Answer(server.JobOneAnswer(id));
            case [var id, "cancel"] when request.Method == HttpMethod.Post:
                return Answer(Counted(await server.CancelJob(uri, id, cancellationToken), server.CancelJobAnswer));
            default:
                return Text(HttpStatusCode.NotFound, "{}", "application/json");
        }
    }

    // The ping goes through the model (its count, and the new epoch that drops a pending sequence); a failing ping is a transport failure.
    private async Task<HttpResponseMessage> PingAnswer(Uri uri, CancellationToken cancellationToken)
    {
        var ping = await server.Ping(uri, cancellationToken);
        return server.FailPing || ping.IsError
            ? throw new HttpRequestException("Connection refused (127.0.0.1)")
            : Text(HttpStatusCode.OK, Ping(ping.Value), "application/json");
    }

    // The model answers with the header the request carried; a status that can't be reached is a transport failure, as the client sees it.
    private async Task<HttpResponseMessage> StatusAnswer(Uri uri, long after, CancellationToken cancellationToken)
    {
        var status = await server.Status(uri, after, cancellationToken);
        return server.FailStatus
            ? throw new HttpRequestException("Connection refused (127.0.0.1)")
            : status.IsError
                ? Answer(RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, status.Error.Code, status.Error.Message))
                : Text(HttpStatusCode.OK, Status(status.Value), "application/json");
    }

    // /sindri/items/{id}, /sindri/items/{id}/timeline and POST /sindri/items/{id}/close (API P3).
    private async Task<HttpResponseMessage> Item(HttpRequestMessage request, string rest, long sequence, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!; // why: HttpClient always sets it on a sent request
        var parts = rest.Split('/');
        return parts switch
        {
            [var id] => Answer(Counted(await server.Item(uri, id, sequence, cancellationToken), server.ItemAnswer(id))),
            [var id, "timeline"] => Answer(Counted(await server.Timeline(uri, id, After(uri), sequence, cancellationToken), server.TimelineAnswer(id, After(uri)))),
            [var id, "close"] when request.Method == HttpMethod.Post =>
                Answer(Counted(await server.CloseItem(uri, id, await Body<CloseItemRequest>(request, cancellationToken), cancellationToken), server.Close)),
            _ => Text(HttpStatusCode.NotFound, "{}", "application/json"),
        };
    }

    private static async Task<T> Body<T>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var bytes = await request.Content!.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false); // why: the client always sends a body on these POSTs
        return Kernel.Json.AwJson.Deserialize<T>(bytes, SindriApiClient.Json).Value;
    }

    // Sindri's caller check (API P1 §6: a human without this start's token, ping, status and the stream included), then the model's own refusal: 403 with ProblemDetails.
    private HttpResponseMessage? Refused(HttpRequestMessage request)
    {
        var sent = Header(request, "X-Sindri-Token");
        if (RequiredToken is { } held && !string.Equals(held, sent, StringComparison.Ordinal))
        {
            return Answer(new RouteAnswer(HttpStatusCode.Forbidden, GoldenFiles.Api("status", sent is null ? "human-no-token" : "human-stale-token")));
        }

        return server.Refusal is { } refusal ? Answer(RouteAnswer.Problem(HttpStatusCode.Forbidden, refusal.Code, refusal.Detail)) : null;
    }

    // The route's golden text as served; the call above went through the model so its counts and gates hold. The one answer
    // the model decides is "views behind" (SND-API-011, a read that carried a sequence the views haven't reached).
    private static RouteAnswer Counted<T>(Kernel.Result<T> result, RouteAnswer answer) =>
        result.IsError && string.Equals(result.Error.Code, SindriApiClient.ViewsBehind, StringComparison.Ordinal)
            ? RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, result.Error.Code, result.Error.Message)
            : answer;

    // A success is JSON; anything else is ProblemDetails, as Sindri's ApiProblems writes it.
    private static HttpResponseMessage Answer(RouteAnswer answer) =>
        Text(answer.Status, answer.Body, answer.IsSuccess ? "application/json" : "application/problem+json");

    private static string? Header(HttpRequestMessage request, string name) =>
        request.Headers.TryGetValues(name, out var values) ? string.Join(',', values) : null;

    private static string? Query(Uri uri, string name) =>
        uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0] == name).Select(p => Uri.UnescapeDataString(p[1])).FirstOrDefault();

    private static bool? Flag(Uri uri, string name) => Query(uri, name) is { } v ? string.Equals(v, "true", StringComparison.Ordinal) : null;

    private static long After(Uri uri) =>
        uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=')).Where(p => p is ["after", _]).Select(p => long.Parse(p[1], CultureInfo.InvariantCulture)).FirstOrDefault();

    private HttpResponseMessage Events(long after, CancellationToken cancellationToken)
    {
        var body = new ChunkStream();
        _ = Task.Run(async () =>
        {
            await foreach (var e in server.Events(new Uri("http://fake/"), after, cancellationToken))
            {
                body.Send(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"id: {e.Sequence}\nevent: {e.Type}\ndata: {Event(e)}\n\n")));
            }

            body.End();
        }, cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) { Headers = { { "Content-Type", "text/event-stream" } } } };
    }

    private static HttpResponseMessage Text(HttpStatusCode code, string body, string type) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, type) };

    /// <summary>A ping body as this handler writes it.</summary>
    internal static string Ping(PingView p) => string.Create(CultureInfo.InvariantCulture, $$"""{"pid":{{p.Pid}},"epoch":{{p.Epoch}}}""");

    /// <summary>An event's data line as this handler writes it: the PublicEvent envelope (API spec §5.3), an empty payload.</summary>
    internal static string Event(EventView e) => string.Create(CultureInfo.InvariantCulture,
        $$"""{"sequence":{{e.Sequence}},"id":"{{Id(e.Sequence * 2)}}","type":"{{e.Type}}","schemaVersion":1,"occurredAt":"{{Time(e.OccurredAt)}}","actor":"sindri","tenant":"local","ring":0,"item":null,"correlationId":"{{Id((e.Sequence * 2) + 1)}}","causationId":null,"traceId":null,"payload":{{EmptyObject}}}""");

    private const string EmptyObject = "{}";

    // The PublicEvent envelope's ids are Guids; the app never reads them, so a number-derived one is enough.
    private static string Id(long n) => "00000000-0000-0000-0000-" + n.ToString("D12", CultureInfo.InvariantCulture);

    /// <summary>A status body as this handler writes it.</summary>
    internal static string Status(StatusView s) => string.Create(CultureInfo.InvariantCulture,
        $$"""{"running":{{Bool(s.Running)}},"pid":{{s.Pid}},"epoch":{{s.Epoch}},"leaseExpiresAt":{{Quoted(s.LeaseExpiresAt)}},"profile":{"live":{{Quoted(s.Profile.Live)}},"problem":{{Quoted(s.Profile.Problem)}},"source":{{Quoted(s.Profile.Source)}},"modelPick":{{Quoted(s.Profile.ModelPick)}},"labelPick":{{Quoted(s.Profile.LabelPick)}},"surfacePick":{{Quoted(s.Profile.SurfacePick)}},"problemKind":{{Quoted(s.Profile.ProblemKind)}}},"services":[{{string.Join(',', s.Services.Select(Service))}}]{{ApiVersion(s.ApiVersion)}}{{Views(s.Views)}}{{Health(s.Health)}}{{Sessions(s.Sessions)}}{{SelfHeal(s.SelfHeal)}}}""");

    // Absent before API P1 (the field doesn't exist on S1's status), so the app must read a status without it.
    private static string ApiVersion(int? version) => version is { } v ? string.Create(CultureInfo.InvariantCulture, $",\"apiVersion\":{v}") : string.Empty;

    // Null until API P2's projector fills them; the status always carries both fields, as Sindri's does. Written with P2's full shape (text, clause, sentence).
    private static string Views(AsOfView? v) => v is null ? ",\"views\":null" : string.Create(CultureInfo.InvariantCulture,
        $$""","views":{"cursor":{{v.Cursor}},"ledgerHead":{{v.LedgerHead}},"projectedAt":{{Quoted(v.ProjectedAt)}},"rebuilding":{{Bool(v.Rebuilding)}},"stalled":{{Bool(v.Stalled)}},"stalledAt":{{Number(v.StalledAt)}},"stalledType":{{Quoted(v.StalledType)}},"text":{{Quoted(v.Text)}}}""");

    private static string Health(HealthView? h) => h is null ? ",\"health\":null" :
        $$""","health":{"word":"{{h.Word}}","problems":[{{string.Join(',', h.Problems.Select(p => $$"""{"code":"{{p.Code}}","text":"{{p.Text}}","clause":{{Quoted(p.Clause)}}}"""))}}],"sentence":{{Quoted(h.Sentence)}}}""";

    // Absent before CO-3 (the spec-shaped status goldens carry none), so a null count is left out.
    private static string Sessions(SessionCountsView? c) => c is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $",\"sessions\":{{\"live\":{c.Live},\"asking\":{c.Asking},\"problems\":{c.Problems}{Running(c.Running)}{ProblemRows(c.ProblemRows)}{Watching(c.Watching)}}}");

    // Left out while there is no draft (#5152), as Sindri leaves it out.
    private static string SelfHeal(SelfHealView? d) => d is null ? string.Empty : string.Create(CultureInfo.InvariantCulture,
        $$""","selfHeal":{"count":{{d.Count}},"newestAt":{{Quoted(d.NewestAt)}},"folder":{{Quoted(d.Folder)}},"unreadable":{{Bool(d.Unreadable)}}}""");

    // Absent on a Sindri that predates the running count, so a null one is left out.
    private static string Running(int? n) => n is { } v ? string.Create(CultureInfo.InvariantCulture, $",\"running\":{v}") : string.Empty;

    // Whether session watching is on (#4316); absent on a Sindri that predates it, so a null is left out.
    private static string Watching(string? watching) => watching is null ? string.Empty : $",\"watching\":{Quoted(watching)}";

    // The counted problems' rows (#4012); absent on a Sindri that predates them, so a null list is left out.
    private static string ProblemRows(IReadOnlyList<SessionProblemView>? rows) =>
        rows is null ? string.Empty : $",\"problemRows\":[{string.Join(',', rows.Select(static r => $$"""{"source":{{Quoted(r.Source)}},"code":{{Quoted(r.Code)}},"text":{{Quoted(r.Text)}}}"""))}]";

    private static string Service(ServiceView v) => $$"""{"name":"{{v.Name}}","every":"{{v.Every}}","lastRun":{{Quoted(v.LastRun)}}}""";

    private static string Number(long? n) => n is { } v ? v.ToString(CultureInfo.InvariantCulture) : "null";

    private static string Bool(bool b) => b ? "true" : "false";

    private static string Quoted(string? s) => s is null ? "null" : $"\"{s}\"";

    private static string Quoted(DateTimeOffset? t) => t is { } v ? $"\"{Time(v)}\"" : "null";

    private static string Time(DateTimeOffset t) => t.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
}
