using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using Aw.Kernel.Events;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Catalog;

public sealed partial class WriteAttributionTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task The_skip_tables_name_only_catalog_write_routes()
    {
        var catalog = (await CatalogWriteTemplates(TestContext.Current.CancellationToken)).Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        var report = StaticProblems(catalog);
        Assert.True(report.Count == 0, string.Join("\n\n", report));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_shards_partition_the_sweep_rows_exactly_once()
    {
        var all = SweepRows();
        var union = Enumerable.Range(0, Shards).SelectMany(s => ApiGoldenRows.Slice(all, s, Shards)).ToList();

        Assert.NotEmpty(all);
        Assert.Equal(all.Count, union.Count);
        Assert.Equal(all.Order(), union.Order());
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_shard_has_its_class()
    {
        var shards = typeof(WriteAttributionTests).Assembly.GetTypes().Select(static t => t.Name).Where(static n => n.StartsWith("WriteAttributionShard", StringComparison.Ordinal)).Order(StringComparer.Ordinal);

        Assert.Equal(Enumerable.Range(0, Shards).Select(static i => string.Create(CultureInfo.InvariantCulture, $"WriteAttributionShard{i}Tests")).Order(StringComparer.Ordinal), shards);   // why: a shard with no class would skip its rows silently
    }

    [Fact, Trait("Lane", "unit")]
    public void A_route_whose_only_event_by_the_launch_is_its_audit_row_stays_uncovered()
    {
        var sweep = new Sweep([new Template("POST", "/sindri/things/{id}"), new Template("POST", "/sindri/other")]);
        List<Callers.CallerRequests.SentRequest> sent = [new("POST", "/sindri/things/a", Task.FromResult(0L)), new("POST", "/sindri/other", Task.FromResult(2L))];
        List<LedgerEvent> events = [Event(1, EventTypes.CommandHandled), Event(2, "item.created"), Event(3, EventTypes.CommandHandled), Event(4, "item.created")];

        Cover(sweep, ("things", "refused"), sent, [0L, 1L], events);

        Assert.False(sweep.Covered.ContainsKey("POST /sindri/things/{id}"), "an audit row alone covered the route");
        Assert.Equal("things/refused (item.created)", sweep.Covered["POST /sindri/other"]);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_uncovered_route_says_what_each_scenario_got_back()
    {
        var sweep = new Sweep([new Template("POST", "/sindri/things/{id}"), new Template("POST", "/sindri/other")]);
        Callers.CallerRequests.SentRequest busy = new("POST", "/sindri/things/a", Task.FromResult(0L)) { Status = HttpStatusCode.ServiceUnavailable };

        Cover(sweep, ("things", "busy"), [busy], [0L], []);

        Assert.Equal("POST /sindri/things/{id}: things/busy answered 503", Uncovered(sweep, "POST /sindri/things/{id}"));
        Assert.Equal("POST /sindri/other: no scenario sent it", Uncovered(sweep, "POST /sindri/other"));
    }

    private static string Uncovered(Sweep sweep, string key) => key + ": " + (
        sweep.Answers.TryGetValue(key, out var got) ? string.Join(", ", Sorted(got))
        : sweep.Sent.ContainsKey(key) ? "sent only by scenarios that threw"
        : "no scenario sent it");

    private static LedgerEvent Event(long sequence, string type)
    {
        var envelope = new EventEnvelope<string>(
            Id: Guid.Empty, Type: type, SchemaVersion: 1, OccurredAt: DateTimeOffset.UnixEpoch, Actor: "session:launch:" + Launch, Tenant: "local", Ring: 0,
            CorrelationId: Guid.Empty, CausationId: null, TraceId: null, Payload: "{}");
        return new LedgerEvent(sequence, Epoch: 1, envelope, IdempotencyKey: type + ":" + sequence.ToString(CultureInfo.InvariantCulture), Item: null);
    }

    private static List<string> OwnProblems(ShardProblems own) => Sections(
    [
        ("these scenarios threw as a launched session:", Sorted(own.Broken)),
        ($"these events were written during a launched session's calls without 'session:launch:{Launch}' as actor:", Sorted(own.Strays)),
    ]);

    /// <summary>What the catalog and the skip tables decide alone, with no scenario run.</summary>
    private static List<string> StaticProblems(HashSet<string> catalog) => Sections(
    [
        ("these _notSwept and _otherProof keys name no catalog write route (misspelt, or the route is gone):",
            Sorted(_notSwept.Keys.Concat(_otherProof.Keys).Where(k => !catalog.Contains(k)))),
        ("_noGolden guard: these entries are not a catalog write; delete the entry:",
            Sorted(_noGolden.Keys.Where(k => !catalog.Contains(k)))),
        ("_onlyRefusals guard: these entries are not a catalog write:",
            Sorted(_onlyRefusals.Keys.Where(k => !catalog.Contains(k)))),
        ("these _noGolden and _onlyRefusals entries do not name #2434:",
            Sorted(_noGolden.Concat(_onlyRefusals).Where(e => !e.Value.Contains("#2434", StringComparison.Ordinal)).Select(e => e.Key))),
    ]);

    /// <summary>What needs the result of every scenario: which routes some scenario sent, and which it covered.</summary>
    private static List<string> CoverageProblems(Sweep sweep, HashSet<string> catalog) => Sections(
    [
        ("UNCOVERED: these catalog write routes appended no event by the launched session in any scenario that sent them (no event, no scenario, or another actor; a route that writes no event goes in _notSwept with its reason, one no golden sends goes in _noGolden with #2434). Only a run of all shards checks this, so repeat it with --filter-class '*WriteAttribution*': one shard alone always passes it:",
            [.. Sorted(catalog.Where(k => !_notSwept.ContainsKey(k) && !_noGolden.ContainsKey(k) && !_otherProof.ContainsKey(k) && !_onlyRefusals.ContainsKey(k) && !sweep.Covered.ContainsKey(k))).Select(k => Uncovered(sweep, k))]),
        ("_noGolden guard: a scenario now sends these entries; move them into the sweep (delete the entry):",
            Sorted(_noGolden.Keys.Where(sweep.Sent.ContainsKey))),
        ("_onlyRefusals guard: no scenario sends these entries, or a scenario now covers them; move them into the sweep or _noGolden:",
            Sorted(_onlyRefusals.Keys.Where(catalog.Contains).Select(k => (k, Why: OnlyRefusalBroken(k, catalog, sweep))).Where(e => e.Why is not null).Select(e => $"{e.k}: {e.Why}"))),
    ]);

    private static List<string> Sections(List<(string Heading, List<string> Items)> sections) =>
        [.. sections.Where(s => s.Items.Count > 0).Select(s => s.Heading + "\n" + string.Join('\n', s.Items))];

    private static string? OnlyRefusalBroken(string key, HashSet<string> catalog, Sweep sweep) =>
        !catalog.Contains(key) ? "not a catalog write"
        : !sweep.Sent.ContainsKey(key) ? "no scenario sent it as the launch"
        : sweep.Covered.TryGetValue(key, out var by) ? "covered by " + by
        : null;

    private static List<string> Sorted(IEnumerable<string> items) => [.. items.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static async Task RunAsLaunchedSession((string Slug, string Scenario) row, Sweep sweep, ShardProblems own, CancellationToken token)
    {
        await using var host = await ApiScenarios.Start(row.Slug, row.Scenario, token);
        var ledger = host.App.Services.GetRequiredService<ILedgerStore>();
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");
        var before = (await ledger.ReadAfter(0, 100_000, token)).Value.Count;
        Exception? failure = null;
        IReadOnlyCollection<Callers.CallerRequests.SentRequest> sent;
        using (Callers.CallerRequests.AsLaunchedSession(Launch, async () => (await ledger.Head(token)).Value, out sent))   // the scenario's own call, with the seeding it does through Human(), as the launched session
        {
            try
            {
                _ = await ApiScenarios.Body(host, row.Slug, row.Scenario, token);
            }
            catch (Exception e) when (e is not OperationCanceledException)   // why: one run lists every broken case, not just the first
            {
                failure = e;
            }
        }

        var keys = sent.Select(s => MatchTemplate(sweep.Templates, s.Method, s.Path)).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        keys.ForEach(k => sweep.Sent[k] = true);
        if (failure is not null)
        {
            own.Broken.Add($"{row.Slug}/{row.Scenario}: {failure.GetType().Name}: {failure.Message.ReplaceLineEndings(" ")}");
            return;
        }

        var marks = await Task.WhenAll(sent.Select(r => r.HeadBefore));
        var events = (await ledger.ReadAfter(0, 100_000, token)).Value.Skip(before).ToList();
        Cover(sweep, row, [.. sent], marks, events);

        // why: setup the human does before the session's first call (a typed-confirmation import) is not the session's; from that call on, every event must be the launch's
        var from = marks.Length == 0 ? long.MaxValue : marks[0];
        foreach (var envelope in events.Where(e => e.Sequence > from).Select(e => e.Envelope).Where(e => IsWrongActor(e.Actor)))
        {
            own.Strays.Add($"{row.Slug}/{row.Scenario}: {envelope.Type} by {envelope.Actor}");
        }
    }

    /// <summary>Each request sent as the launch covers its route when an event by the launch lands between its mark and the next request's, so no request's write can cover another's.</summary>
    // why: a write that lands after its own response (a job's later events) falls into the next request's window; harmless while every seeding job is
    // followed by a GET (FetchAfterBuild), which matches no write template; a seeding job followed by an own WRITE call is the gap noted on #2434
    private static void Cover(Sweep sweep, (string Slug, string Scenario) row, List<Callers.CallerRequests.SentRequest> sent, long[] marks, List<LedgerEvent> events)
    {
        for (var i = 0; i < sent.Count; i++)
        {
            var (start, end) = (marks[i], i + 1 < marks.Length ? marks[i + 1] : long.MaxValue);
            if (MatchTemplate(sweep.Templates, sent[i].Method, sent[i].Path) is not { } key)
            {
                continue;
            }

            var status = sent[i].Status is { } code ? ((int)code).ToString(CultureInfo.InvariantCulture) : "(status not read)";
            sweep.Answers.GetOrAdd(key, static _ => []).Add($"{row.Slug}/{row.Scenario} answered {status}");
            if (events.Find(e => e.Sequence > start && e.Sequence <= end && IsByLaunch(e.Envelope.Actor) && !IsAuditRow(e)) is { } by)
            {
                sweep.Covered[key] = $"{row.Slug}/{row.Scenario} ({by.Envelope.Type})";
            }
        }
    }

    // why: every attempt, a refused one too, appends its 'command.handled' audit row with the caller's actor (AuditTrail.Record), so that row proves
    // nothing about the route's own write; strays still count it, so an audit row by the wrong actor fails
    private static bool IsAuditRow(LedgerEvent e) => string.Equals(e.Envelope.Type, EventTypes.CommandHandled, StringComparison.Ordinal);

    /// <summary>The catalog template a sent request belongs to: same method, same segment count, every literal segment equal; the most literal segments win.</summary>
    private static string? MatchTemplate(IReadOnlyList<Template> templates, string method, string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return templates
            .Where(t => string.Equals(t.Method, method, StringComparison.Ordinal) && t.Matches(segments))
            .OrderByDescending(static t => t.Literals)
            .Select(static t => t.Key)
            .FirstOrDefault();
    }

    private static async Task<List<Template>> CatalogWriteTemplates(CancellationToken ct)
    {
        await using var host = await GoldenHost.Start(temporary: true, ct);
        return [.. host.App.Services.GetRequiredService<ICommandCatalog>().Rows
            .Where(IsWrite)
            .Select(static row => new Template(row.Method!, row.Route!))
            .DistinctBy(static t => t.Key, StringComparer.Ordinal)];
    }

    private static bool IsWrite(CommandRow row) =>
        (string.Equals(row.Method, "POST", StringComparison.Ordinal) || string.Equals(row.Method, "PUT", StringComparison.Ordinal) || string.Equals(row.Method, "DELETE", StringComparison.Ordinal) || string.Equals(row.Method, "PATCH", StringComparison.Ordinal))
        && row.Route is { Length: > 1 }
        && row.Class is not (ActionClass.Local or ActionClass.StepReport);

    private sealed record Template(string Method, string Route)
    {
        private readonly string[] _segments = Route.Split('/', StringSplitOptions.RemoveEmptyEntries);

        public string Key => Method + " " + Route;

        public int Literals => _segments.Count(static s => !IsParameter(s));

        public bool Matches(string[] sent) =>
            sent.Length == _segments.Length && _segments.Zip(sent).All(static p => IsParameter(p.First) || string.Equals(p.First, p.Second, StringComparison.Ordinal));

        private static bool IsParameter(string segment) => segment.StartsWith('{') && segment.EndsWith('}');
    }

    private sealed class Sweep(IReadOnlyList<Template> templates)
    {
        public IReadOnlyList<Template> Templates { get; } = templates;

        /// <summary>Catalog write keys some scenario sent, whether or not the call appended an event.</summary>
        public ConcurrentDictionary<string, bool> Sent { get; } = new(StringComparer.Ordinal);

        /// <summary>Catalog write keys sent by a scenario whose calls appended an event by the launch; the value names one such scenario and the event type.</summary>
        public ConcurrentDictionary<string, string> Covered { get; } = new(StringComparer.Ordinal);

        /// <summary>What each scenario that sent a route got back.</summary>
        public ConcurrentDictionary<string, ConcurrentBag<string>> Answers { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>What one shard's own rows did wrong; each shard asserts its own, never another's.</summary>
    private sealed class ShardProblems
    {
        public ConcurrentBag<string> Strays { get; } = [];

        public ConcurrentBag<string> Broken { get; } = [];
    }

    /// <summary>
    /// Scenarios about the human's own credentials or an app origin: a launched session has no such reading. Also the 'session wrap' routes: the
    /// caller there is the wrapper of the route's own launch, proven by that launch's secret (X-Sindri-Launch-Secret), never another launched session.
    /// </summary>
    private static bool IsNotASessionCall((string Slug, string Scenario) row) =>
        string.Equals(row.Slug, "sessions-id-heartbeat", StringComparison.Ordinal)
        || string.Equals(row.Slug, "sessions-id-exit", StringComparison.Ordinal)
        || row.Scenario.StartsWith("human-", StringComparison.Ordinal)
        || row.Scenario.StartsWith("prover-", StringComparison.Ordinal)
        || row.Scenario.StartsWith("unknown-caller", StringComparison.Ordinal)
        || row.Scenario.StartsWith("refused-origin", StringComparison.Ordinal);

    private static bool IsByLaunch(string actor) => string.Equals(actor, "session:launch:" + Launch, StringComparison.Ordinal);

    /// <summary>A launched session's call must not leave the human's actor, the scope's default host actor, or a session actor without the launch.</summary>
    private static bool IsWrongActor(string actor) =>
        !IsByLaunch(actor)
        && (actor.StartsWith("human:", StringComparison.Ordinal) || actor.StartsWith("session:", StringComparison.Ordinal) || string.Equals(actor, "host:sindri", StringComparison.Ordinal));
}
