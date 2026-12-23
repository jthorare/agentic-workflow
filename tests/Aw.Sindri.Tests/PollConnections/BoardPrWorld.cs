using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.PollConnections;

/// <summary>A card that links acme/web#7, one GitHub connection that covers acme/web and acme/other, and a poller that returns scripted events per kind.</summary>
internal sealed class BoardPrWorld
{
    private readonly bool _observe;
    private readonly EventFactory _factory;
    private FlakyViewStore? _cards;

    private BoardPrWorld(bool observe)
    {
        _observe = observe;
        _factory = new EventFactory(EventScope.ControlPlane, Poll.Connections.Clock, Poll.Connections.Ids, SliceHarness.Json, Poll.Connections.Callers);
    }

    public PollWorld Poll { get; } = new();

    public InMemoryViewStore Views { get; } = new(SliceHarness.Json);

    /// <summary>What the observation step reads the cards through; its reads can be made to fail.</summary>
    public FlakyViewStore Cards => _cards ??= new FlakyViewStore(Views);

    public BoardPrPoller Poller { get; } = new();

    public InMemorySindriStore Ledger => Poll.Connections.Ledger;

    private static ConnectionName Name { get; } = ConnectionName.Parse("github:work").Value;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static async Task<BoardPrWorld> Create(bool observe)
    {
        var world = new BoardPrWorld(observe);
        _ = await world.Poll.Connections.Store.Upsert(ConnectionSamples.Oauth(Name), Cancel);
        await world.Poll.Connections.Hold();
        var added = new BoardCardAdded(BoardCardId.From("crd_" + new string('1', 32)), BoardId.From("brd_" + new string('1', 32)), "Todo", "work", IssueKey: null, "acme/web#7");
        _ = (await world.Poll.Connections.Ledger.Append(world._factory.Entry(EventTypes.BoardCardAdded, added, "board.card.added:1"), world.Poll.Connections.Held.Current!, Cancel)).Value;   // why: Hold() above set it
        _ = await world.Views.Open(1, Cancel);
        var page = (await world.Poll.Connections.Ledger.ReadAfter(0, 10, Cancel)).Value;
        _ = (await world.Views.Apply(page, [new BoardCardsProjection(world._factory)], KnownInstants.Epoch, Cancel)).Value;
        return world;
    }

    public static PolledEvent Pull(string delivery, EventKind kind, string repo, int number, params (string Name, string Value)[] fields) =>
        new(delivery, kind, KnownInstants.Epoch, fields.Append(("repo", repo)).Append(("number", number.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .ToDictionary(static f => f.Item1, static f => f.Item2, StringComparer.Ordinal));

    public async Task<Result<ScheduledResult>> Tick()
    {
        var connections = Poll.Connections;
        var service = new PollConnectionsService(
            new PollGroupSource(Poll.Workflows, new BoardPrObservations(Cards, connections.Store, [Poller])), new GroupReader(connections.Store, [Poller], Poll.CatchUp()),
            Poll.Cursors, Poll.Wake, new ObservingProfile(_observe), connections.Clock);
        return await service.Run(await connections.Tick(), Cancel);
    }

    /// <summary>Saves and activates a workflow that the connection's events of a kind start.</summary>
    public async Task Watch(EventKind kind)
    {
        var config = new JsonObject { ["connection"] = "github:work", ["event"] = kind.Key };
        var id = WorkflowId.From("WF-" + new string('1', 32));
        var spec = new GraphSpec(1, "on-merge", Description: null, Concurrency: null, Resources: null, [new GraphNode(NodeId.From("start"), "connection_event", Title: null, config)], []);
        _ = (await Poll.Workflows.Create(id, WorkflowSlug.From("on-merge"), spec, "owner", Cancel)).Value;
        _ = (await Poll.Workflows.Activate(id, 1, Cancel)).Value;
    }

    public IReadOnlyList<BoardPrObserved> Observed() =>
    [
        .. Poll.Connections.Ledger.Events.Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardPrObserved, StringComparison.Ordinal))
            .Select(e => _factory.Payload<BoardPrObserved>(e).Value),
    ];

    public async Task Disconnect() =>
        _ = await Poll.Connections.Store.Upsert(ConnectionSamples.Oauth(Name, ConnectionStatus.NeedsSignIn), Cancel);

    public async Task<PollCursor?> Cursor(EventKind kind) =>
        (await Poll.Cursors.List(Cancel)).Value.SingleOrDefault(c => c.Connection == Name && c.Kind == kind);

    private sealed class ObservingProfile(bool observe) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken)
        {
            var profile = new SindriProfile(1, "thor", Workflow: new WorkflowSettings(Poll: new PollSettings(ObserveBoardPrs: observe)));
            return ValueTask.FromResult<Result<LoadedProfile?>>(new LoadedProfile(profile, ProfileHashing.Of("p"u8), "/home/profile.yaml"));
        }
    }
}
