using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.DeliverDigest;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Digests;

/// <summary>
/// The 'digest' service over the real ledger, the real needs-you and Home projections and a clock the test moves. Everything a test records is projected before the next pass, as the projector
/// does. <see cref="Restart"/> makes a new service over the same ledger, which is all a process restart leaves.
/// </summary>
internal sealed class DigestRig
{
    private static readonly BuiltInService _sync = new(ServiceName.From("index-sync"), new Cadence(TimeSpan.FromMinutes(5)));

    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");

    private LeaseGrant? _grant;
    private long _projected;
    private int _keys;
    private DigestService _service;

    public DigestRig(string now, DigestSettings? settings)
    {
        V.Slice.Clock.SetUtcNow(At(now));
        Set(settings);
        V.Publish(stalledAt: null);
        _service = Service(V.Slice.Store);
    }

    public ViewsHarness V { get; } = new(_sync);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>Writes the profile's 'digest:' block.</summary>
    public void Set(DigestSettings? settings)
    {
        var loaded = SliceHarness.Profile();
        V.Slice.Profiles.Live = loaded with { Profile = loaded.Profile with { Digest = settings } };
    }

    /// <summary>A new process over the same ledger, appending through <paramref name="ledger"/> when given.</summary>
    public void Restart(ILedgerStore? ledger = null) => _service = Service(ledger ?? V.Slice.Store);

    /// <summary>One pass at <paramref name="now"/>.</summary>
    public async Task<Result<ScheduledResult>> Pass(string now)
    {
        V.Slice.Clock.SetUtcNow(At(now));
        var result = await _service.Run(new ScheduledRun(await Grant(), V.Slice.Clock.GetUtcNow()), Token);
        await Project();
        return result;
    }

    /// <summary>A pass every ten minutes from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public async Task Passes(string from, string to)
    {
        for (var now = At(from); now <= At(to); now = now.AddMinutes(10))
        {
            Assert.True((await Pass(now.ToString("O", CultureInfo.InvariantCulture))).IsSuccess);
        }
    }

    /// <summary>A run of the 'index-sync' service.</summary>
    public Task Sync(ServiceOutcome outcome) => Record(EventTypes.ServiceRan,
        new ServiceRan(V.Slice.Ids.New<CommandId>(), ServiceName.From("index-sync"), V.Slice.Clock.GetUtcNow(), outcome, outcome == ServiceOutcome.Failed ? "SND-SCHED-001" : null));

    /// <summary>A run of the 'nightly' workflow that its schedule started, and how it ended.</summary>
    public Task Nightly(int occurrence, bool ok, string mode = WorkflowRunMode.Live) => Ended(WorkflowRunId.Of(WorkflowSlug.From("nightly"), 3, occurrence), """{"kind":"schedule"}""", ok, mode);

    /// <summary>A run of the 'board-pipeline' workflow for one card, and how it ended; with no <paramref name="trigger"/> nothing says what started it, as for an old event.</summary>
    public Task Card(int card, bool ok, string? trigger = """{"kind":"manual","by":"human:ui"}""") => Ended(WorkflowRunId.Of(WorkflowSlug.From("board-pipeline"), 1, card), trigger, ok, WorkflowRunMode.Live);

    /// <summary>A decision that waits on the owner.</summary>
    public Task Ask(string id, string project) => Raise(HomeRowSamples.Row(id) with
    {
        Kind = HomeKind.Question,
        Title = "Which one?",
        Decision = new HomeDecision(id, "facts", HomeDecisionFacts.None, [new HomeSurface("aw-meta", id)], [], HomeUrgency.Blocking, "Answer the question", project),
    });

    /// <summary>Records one event and projects it.</summary>
    public async Task Record<TPayload>(string type, TPayload payload)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"test:{++_keys}");
        Assert.True((await V.Slice.Store.Append(V.Slice.Events.Entry(type, payload, key), await Grant(), Token)).IsSuccess);
        await Project();
    }

    /// <summary>Every digest event of <paramref name="type"/>, oldest first.</summary>
    public IReadOnlyList<DigestRecord> Records(string type) =>
        [.. V.Slice.Store.Events.Where(e => string.Equals(e.Envelope.Type, type, StringComparison.Ordinal)).Select(e => V.Slice.Events.Payload<DigestRecord>(e).Value)];

    /// <summary>The delivered digests, oldest first.</summary>
    public IReadOnlyList<DigestRecord> Delivered() => Records(EventTypes.DigestDelivered);

    /// <summary>The needs-you rows as they stand.</summary>
    public async Task<IReadOnlyList<NeedsYouRow>> NeedsYou() => [.. (await V.Views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, Token)).Value.Select(static r => r.Row)];

    // The run's events; a live one that failed also raises the row the 'home-runs' collector makes of it.
    private async Task Ended(WorkflowRunId run, string? trigger, bool ok, string mode)
    {
        var now = V.Slice.Clock.GetUtcNow();
        if (trigger is not null)
        {
            await Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, _workflow, 1, trigger, "service:workflow", mode));
        }

        await Record(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, ok ? "succeeded" : "failed", ok ? null : "boom", "service:workflow", mode));
        if (!ok && mode == WorkflowRunMode.Live)
        {
            var failed = new WorkflowRun(run, _workflow, 1, trigger ?? "{}", WorkflowRunStatus.Failed, Outputs: null, Error: "boom", ItemId: null, now, now);
            await Raise(HomeRunRows.Failed(failed, now, new PassThroughScrubber()).Row);
        }
    }

    private Task Raise(HomeRow row) => Record(EventTypes.HomeRowRaised, new HomeRowRaised(row, []));

    private async Task<LeaseGrant> Grant() => _grant ??= await V.Slice.HoldLease();

    private DigestService Service(ILedgerStore ledger) =>
        new(V.Slice.Profiles, new DigestReads(V.Slice.Store, V.Slice.Events, new StoreHomeView(V.Views), V.Views), ledger, V.Slice.Events, V.Progress, V.Slice.Clock);

    private async Task Project()
    {
        var page = V.Slice.Store.Events.Where(e => e.Sequence > _projected).ToList();
        if (page.Count > 0)
        {
            await V.Apply(page);
            _projected = page[^1].Sequence;
        }
    }

    // The Home rows of the views store, paged by the one rule.
    private sealed class StoreHomeView(IViewReader views) : IHomeViewReader
    {
        public async ValueTask<Result<HomePage>> List(HomeQuery query, CancellationToken cancellationToken)
        {
            var rows = await views.List<HomeRow>(ViewNames.HomeRows, cancellationToken);
            return rows.IsError ? rows.Error : HomePaging.Page(rows.Value, query);
        }

        public async ValueTask<Result<HomeRow?>> Get(HomeRowId id, CancellationToken cancellationToken) =>
            await views.Get<HomeRow>(ViewNames.HomeRows, id.Value, cancellationToken);
    }
}
