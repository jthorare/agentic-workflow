using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Infrastructure.Mate;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A ledger in memory, the classifier over it, and the scratch store on a temp directory.</summary>
internal sealed class MateScanWorld : IDisposable
{
    private readonly EventFactory _factory;
    private LeaseGrant? _grant;
    private int _key;

    public MateScanWorld()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        Ledger = new InMemorySindriStore(clock, Probe);
        var ids = new SequentialIdGenerator();
        _factory = new EventFactory(EventScope.ControlPlane, clock, ids, SliceHarness.Json, new Core.Commands.AsyncLocalCallerContextAccessor(ids));
    }

    public FakeProcessProbe Probe { get; } = new();

    public InMemorySindriStore Ledger { get; }

    public string Directory { get; } = System.IO.Directory.CreateTempSubdirectory("mate-scan-").FullName;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static BoardCardId Card(char digit) => BoardCardId.From("crd_" + new string(digit, 32));

    public static WorkflowRunId Run(int occurrence) => WorkflowRunId.Of(WorkflowSlug.From("build"), 1, occurrence);

    /// <summary>Appends one event and returns its sequence.</summary>
    public async Task<long> Add<TPayload>(string type, TPayload payload)
    {
        _grant ??= (await Ledger.Acquire(Probe.Self(), Cancel)).Value;
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{type}:{++_key}");
        return (await Ledger.Append(_factory.Entry(type, payload, key), _grant, Cancel)).Value.Sequence;
    }

    /// <summary>A run a card's column binding started.</summary>
    public Task<long> Start(WorkflowRunId run, BoardCardId card) => Add(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(
        run, WorkflowId.From("WF-" + new string('0', 32)), 1, "{\"kind\":\"board_binding\",\"cardId\":\"" + card.Value + "\"}", "owner", "live"));

    public Task<long> Finish(WorkflowRunId run, string status) => Add(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, status, Error: null, "owner", "live"));

    public MateEventClassifier Classifier(long maxBytes = SqliteMateScanIndexFactory.DefaultMaxBytes) =>
        new(Ledger, _factory, new SqliteMateScanIndexFactory(Directory, maxBytes));

    /// <summary>The events after a cursor up to the head, or a cutoff.</summary>
    public async Task<IReadOnlyList<MateEvent>> Scan(long after = 0, long? cutoff = null)
    {
        using var found = (await Classifier().Classify(after, cutoff ?? (await Ledger.Head(Cancel)).Value, Cancel)).Value;
        return found.Read(0, 1000).Value;
    }

    public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
}
