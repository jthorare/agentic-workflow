using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.ModelHistory;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Todos;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Views;

/// <summary>
/// The views a query slice reads, in memory: the slice harness, an in-memory views store folded through the real
/// projections, and the projector's progress, published after each fold as the projector does after a page.
/// </summary>
internal sealed class ViewsHarness
{
    private const string SeedType = "test.views-harness.seed";
    private readonly IReadOnlyList<IProjection> _projections;
    private long _sequence;

    public ViewsHarness(params BuiltInService[] builtIns)
    {
        Progress = FirstPass.Progress(Slice.Clock);
        _projections =
        [
            new ServicesProjection(Slice.Events),
            new ProfileProjection(Slice.Events),
            new RequestsProjection(Slice.Events, new PassThroughScrubber()),
            new ItemsProjection(Slice.Events, new PassThroughScrubber()),
            new ItemAliasesProjection(Slice.Events),
            new ItemLinksProjection(Slice.Events),
            new ItemTimelineProjection(SliceHarness.Json, new PassThroughScrubber()),
            new NeedsYouProjection(Slice.Events, new PassThroughScrubber(), builtIns),
            new JobsProjection(Slice.Events),
            new LaunchesProjection(Slice.Events),
            new CodeIndexProjection(Slice.Events),
            new ModelHistoryProjection(Slice.Events),
            new ProjectsProjection(Slice.Events),
            new RunsProjection(Slice.Events),
            new TodosProjection(Slice.Events),
            new HomeProjection(Slice.Events),
            new BoardsProjection(Slice.Events),
            new BoardCardsProjection(Slice.Events),
            new InboxTriageProjection(Slice.Events),
        ];
    }

    public SliceHarness Slice { get; } = new();

    public InMemoryViewStore Views { get; } = new(SliceHarness.Json);

    public ProjectorProgress Progress { get; }

    /// <summary>Folds one recorded <paramref name="type"/> event through the projections, then publishes the cursor at it.</summary>
    public async Task Fold<TPayload>(string type, TPayload payload)
    {
        var ct = TestContext.Current.CancellationToken;
        _ = (await Views.Open(ViewSchema.Version, ct)).Value;
        var applied = (await Views.Apply([Recorded.Of(Slice.Events, type, payload, ++_sequence)], _projections, Slice.Clock.GetUtcNow(), ct)).Value;
        Assert.Null(applied.Stall);
        Publish(stalledAt: null);
    }

    /// <summary>Folds one recorded <paramref name="type"/> event about <paramref name="item"/>, as the ledger stores it with its item set.</summary>
    public async Task Fold<TPayload>(string type, TPayload payload, ItemId item)
    {
        var ct = TestContext.Current.CancellationToken;
        _ = (await Views.Open(ViewSchema.Version, ct)).Value;
        var applied = (await Views.Apply([Recorded.Of(Slice.Events, type, payload, ++_sequence, item)], _projections, Slice.Clock.GetUtcNow(), ct)).Value;
        Assert.Null(applied.Stall);
        Publish(stalledAt: null);
    }

    /// <summary>Folds one recorded <paramref name="type"/> event whose payload text <paramref name="edit"/> changes after it is written (a field the payload record doesn't have yet).</summary>
    public async Task Fold<TPayload>(string type, TPayload payload, ItemId item, Func<string, string> edit)
    {
        var ct = TestContext.Current.CancellationToken;
        _ = (await Views.Open(ViewSchema.Version, ct)).Value;
        var recorded = Recorded.Of(Slice.Events, type, payload, ++_sequence, item);
        var applied = (await Views.Apply([recorded with { Envelope = recorded.Envelope with { Payload = edit(recorded.Envelope.Payload) } }], _projections, Slice.Clock.GetUtcNow(), ct)).Value;
        Assert.Null(applied.Stall);
        Publish(stalledAt: null);
    }

    /// <summary>Folds ledger events as they were recorded (the sequences are theirs), then publishes the views as caught up to the last.</summary>
    /// <param name="page">The recorded events, in order.</param>
    /// <returns>The task.</returns>
    public async Task Apply(IReadOnlyList<LedgerEvent> page)
    {
        var ct = TestContext.Current.CancellationToken;
        _ = (await Views.Open(ViewSchema.Version, ct)).Value;
        var applied = (await Views.Apply(page, _projections, Slice.Clock.GetUtcNow(), ct)).Value;
        Assert.Null(applied.Stall);
        _sequence = page[^1].Sequence;
        Publish(stalledAt: null);
    }

    /// <summary>Publishes the projector at the last folded sequence, fresh or stalled at <paramref name="stalledAt"/>.</summary>
    public void Publish(long? stalledAt) => Progress.Publish(new ViewsStatus(_sequence, Math.Max(_sequence, stalledAt ?? 0), Slice.Clock.GetUtcNow(),
        Rebuilding: false, Stalled: stalledAt is not null, stalledAt, stalledAt is null ? null : "service.ran"));

    /// <summary>Writes rows straight into <paramref name="views"/>, the way a fold would.</summary>
    /// <param name="views">The views <paramref name="write"/> writes into.</param>
    /// <param name="write">The row write delegate.</param>
    /// <returns>The task.</returns>
    public async Task Seed(IReadOnlyList<string> views, Func<IViewRows, ValueTask<Result<Unit>>> write)
    {
        var ct = TestContext.Current.CancellationToken;
        _ = (await Views.Open(ViewSchema.Version, ct)).Value;
        var seed = Recorded.Of(Slice.Events, SeedType, new ServiceRan(Slice.Ids.New<CommandId>(), ServiceName.From("heartbeat"), Slice.Clock.GetUtcNow(), ServiceOutcome.Ok, Code: null), ++_sequence);
        var applied = (await Views.Apply([seed], [new SeedRows(views, write)], Slice.Clock.GetUtcNow(), ct)).Value;
        Assert.Null(applied.Stall);
    }

    private sealed class SeedRows(IReadOnlyList<string> views, Func<IViewRows, ValueTask<Result<Unit>>> write) : IProjection
    {
        public IReadOnlyList<string> Views { get; } = views;

        public bool Handles(string eventType) => eventType == SeedType;

        public ValueTask<Result<Unit>> Apply(LedgerEvent recorded, IViewRows target, CancellationToken cancellationToken) => write(target);
    }
}
